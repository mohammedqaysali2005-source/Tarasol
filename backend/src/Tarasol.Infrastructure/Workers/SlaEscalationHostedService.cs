using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Workers;

public sealed class SlaEscalationHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SlaEscalationHostedService> _logger;

    public SlaEscalationHostedService(IServiceScopeFactory scopeFactory, ILogger<SlaEscalationHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunEscalationCycleAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Error in SlaEscalationHostedService cycle.");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }

    public async Task<int> RunEscalationCycleAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IServerClock>();
        var utcNowOffset = clock.UtcNow;
        var utcNow = utcNowOffset.UtcDateTime;

        var run = new ScheduledJobRun("SlaEscalationJob", utcNow);
        db.ScheduledJobRuns.Add(run);

        var processedCount = 0;
        var warningsCount = 0;
        var expiringNotificationsCount = 0;
        var expiredBatchesCount = 0;

        try
        {
            var holidays = (await db.OfficialHolidays.AsNoTracking().Select(h => h.HolidayDateGregorian).ToListAsync(cancellationToken)).ToHashSet();
            var policies = await db.SlaPolicies.AsNoTracking().Where(p => p.IsActive).ToListAsync(cancellationToken);

            // Pre-load active users and delegations to eliminate N+1 queries (M3-P03)
            var activeUsers = await db.Users
                .AsNoTracking()
                .Where(u => u.IsActive && !u.IsDeleted)
                .Select(u => new
                {
                    u.Id,
                    u.EmployeeId,
                    DepartmentId = u.Employee.DepartmentId,
                    SectionId = u.Employee.SectionId,
                    u.MaxClearanceLevel,
                    u.ExcludeFromInboxes,
                    RoleCode = u.RoleTemplate.Code
                })
                .ToListAsync(cancellationToken);

            var userByEmployee = activeUsers
                .GroupBy(u => u.EmployeeId)
                .ToDictionary(g => g.Key, g => g.First());

            var activeDelegatesByDelegator = (await db.AuthorityDelegations
                .AsNoTracking()
                .Where(d => !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= utcNow && d.EndDateUtc >= utcNow)
                .Select(d => new { d.DelegatorUserId, d.DelegateUserId })
                .ToListAsync(cancellationToken))
                .GroupBy(d => d.DelegatorUserId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.DelegateUserId).Distinct().ToList());

            var recentWarningCutoff = utcNow.AddHours(-24);
            var recentWarningCorrIds = (await db.NotificationItems
                .AsNoTracking()
                .Where(n => n.Category == "SlaWarning" && n.CreatedAtUtc >= recentWarningCutoff && n.CorrespondenceId != null)
                .Select(n => n.CorrespondenceId!.Value)
                .ToListAsync(cancellationToken))
                .ToHashSet();

            // Paginated loop prevents Take(200) starvation (M3-P01)
            const int batchSize = 200;
            var skip = 0;
            while (true)
            {
                var openRoutings = await db.CorrespondenceRoutings
                    .Include(r => r.Correspondence)
                    .Where(r => r.Status != RoutingStatus.Completed &&
                                r.Status != RoutingStatus.Returned &&
                                r.Status != RoutingStatus.ArchivedCopy &&
                                r.EscalationLevel < 2 &&
                                !r.Correspondence.IsSettled &&
                                r.Correspondence.Status != CorrespondenceStatus.Archived &&
                                r.Correspondence.Status != CorrespondenceStatus.Closed &&
                                (r.StepDueDateUtc != null || r.Correspondence.DueDateUtc != null))
                    .OrderBy(r => r.StepDueDateUtc ?? r.Correspondence.DueDateUtc)
                    .ThenBy(r => r.Id)
                    .Skip(skip)
                    .Take(batchSize)
                    .ToListAsync(cancellationToken);

                if (openRoutings.Count == 0)
                {
                    break;
                }

                skip += openRoutings.Count;

                foreach (var routing in openRoutings)
                {
                    var corr = routing.Correspondence;
                    var due = routing.StepDueDateUtc ?? corr.DueDateUtc;
                    var startUtc = routing.StepDueDateUtc.HasValue ? routing.SentAtUtc : corr.RegisteredAtUtc;
                    var policy = policies.FirstOrDefault(p => p.Priority == corr.Priority && p.Direction == corr.Direction)
                                 ?? policies.FirstOrDefault(p => p.Priority == corr.Priority && p.Direction == null);
                    var warnPct = policy?.WarningThresholdPercent ?? 75;

                    var eval = WorkdayCalculator.EvaluateSla(
                        utcNowOffset,
                        new DateTimeOffset(startUtc, TimeSpan.Zero),
                        due.HasValue ? new DateTimeOffset(due.Value, TimeSpan.Zero) : null,
                        warnPct,
                        corr.IsSettled,
                        null,
                        holidays);

                    if (eval.State is not (SlaHealthState.Overdue or SlaHealthState.ApproachingBreach))
                    {
                        continue;
                    }

                    // Determine recipient users while enforcing clearance & scoping (M3-S01, M3-B08)
                    var recipientUserIds = new HashSet<Guid>();
                    Guid? primaryAssigneeUserId = null;
                    if (routing.ToEmployeeId.HasValue && userByEmployee.TryGetValue(routing.ToEmployeeId.Value, out var empUser))
                    {
                        primaryAssigneeUserId = empUser.Id;
                        recipientUserIds.Add(empUser.Id);
                    }
                    else
                    {
                        var groupUsers = activeUsers.Where(u =>
                            !u.ExcludeFromInboxes &&
                            u.MaxClearanceLevel >= corr.SecrecyLevel &&
                            u.DepartmentId == routing.ToDepartmentId &&
                            (!routing.ToSectionId.HasValue || u.SectionId == routing.ToSectionId.Value));
                        foreach (var gu in groupUsers)
                        {
                            recipientUserIds.Add(gu.Id);
                        }
                    }

                    var restrictToRecipient = primaryAssigneeUserId.HasValue || corr.SecrecyLevel >= SecrecyLevel.Secret;

                    if (eval.State == SlaHealthState.ApproachingBreach &&
                        routing.EscalationLevel == 0 &&
                        !recentWarningCorrIds.Contains(corr.Id))
                    {
                        recentWarningCorrIds.Add(corr.Id);
                        foreach (var uid in recipientUserIds)
                        {
                            db.NotificationItems.Add(new NotificationItem(
                                uid,
                                corr.Id,
                                "SlaWarning",
                                $"اقتراب انتهاء المهلة: {corr.RegistryNumber}",
                                $"تبقى {eval.RemainingWorkdays} يوم عمل على مهلة المعاملة ({corr.Subject}).",
                                "Warning",
                                utcNow));

                            db.OutboxMessages.Add(new OutboxMessage(utcNow, "SlaWarning", JsonSerializer.Serialize(new
                            {
                                TargetUserId = uid.ToString(),
                                routingId = routing.Id,
                                correspondenceId = corr.Id,
                                registryNumber = corr.RegistryNumber,
                                subject = corr.Subject,
                                dueDateUtc = due,
                                workdaysRemaining = eval.RemainingWorkdays,
                                isOverdue = false,
                                serverTimestampUtc = utcNowOffset
                            })));
                        }
                        warningsCount++;
                        continue;
                    }

                    if (eval.State != SlaHealthState.Overdue)
                    {
                        continue;
                    }

                    var targetWorkdays = policy?.TargetResponseWorkdays ?? 3;
                    var execExtraWorkdays = policy is not null
                        ? Math.Max(1, policy.EscalationToExecutiveWorkdays - targetWorkdays)
                        : 4;
                    var desiredLevel = (byte)(eval.OverdueWorkdays >= execExtraWorkdays ? 2 : 1);
                    if (desiredLevel <= routing.EscalationLevel)
                    {
                        continue;
                    }

                    routing.Escalate(desiredLevel, utcNow);

                    var allTargets = new HashSet<Guid>(recipientUserIds);
                    foreach (var uid in recipientUserIds)
                    {
                        if (activeDelegatesByDelegator.TryGetValue(uid, out var delegates))
                        {
                            foreach (var delUid in delegates)
                            {
                                if (allTargets.Add(delUid))
                                {
                                    db.NotificationItems.Add(new NotificationItem(
                                        delUid,
                                        corr.Id,
                                        "SlaBreach",
                                        $"تأخر عن المهلة (بالتفويض): {corr.RegistryNumber}",
                                        $"المعاملة المفوّضة ({corr.Subject}) تجاوزت المهلة المحددة بمقدار {eval.OverdueWorkdays} يوم عمل.",
                                        "Urgent",
                                        utcNow));

                                    db.OutboxMessages.Add(new OutboxMessage(utcNow, "SlaWarning", JsonSerializer.Serialize(new
                                    {
                                        TargetUserId = delUid.ToString(),
                                        correspondenceId = corr.Id,
                                        registryNumber = corr.RegistryNumber,
                                        subject = corr.Subject,
                                        dueDateUtc = due,
                                        workdaysRemaining = 0,
                                        isOverdue = true,
                                        escalationLevel = desiredLevel,
                                        delegated = true,
                                        serverTimestampUtc = utcNowOffset
                                    })));
                                }
                            }
                        }
                    }

                    foreach (var uid in recipientUserIds)
                    {
                        db.NotificationItems.Add(new NotificationItem(
                            uid,
                            corr.Id,
                            "SlaBreach",
                            $"تأخر عن المهلة (مستوى {desiredLevel}): {corr.RegistryNumber}",
                            $"تجاوزت المعاملة ({corr.Subject}) المهلة المحددة بمقدار {eval.OverdueWorkdays} يوم عمل.",
                            "Urgent",
                            utcNow));
                    }

                    var payload = JsonSerializer.Serialize(new
                    {
                        TargetUserId = primaryAssigneeUserId?.ToString(),
                        TargetDepartmentId = restrictToRecipient || routing.ToSectionId.HasValue ? null : routing.ToDepartmentId.ToString(),
                        TargetSectionId = restrictToRecipient ? null : routing.ToSectionId?.ToString(),
                        routingId = routing.Id,
                        correspondenceId = corr.Id,
                        registryNumber = corr.RegistryNumber,
                        subject = corr.Subject,
                        dueDateUtc = due,
                        workdaysRemaining = 0,
                        isOverdue = true,
                        escalationLevel = desiredLevel,
                        serverTimestampUtc = utcNowOffset
                    });

                    db.OutboxMessages.Add(new OutboxMessage(utcNow, "SlaWarning", payload));
                    processedCount++;
                }

                if (openRoutings.Count < batchSize)
                {
                    break;
                }
            }

            // Broadcast DocumentExpiring alerts for archive records nearing retention expiry
            var hijriNow = Domain.ValueObjects.OfficialHijriDate.FromServerUtc(utcNowOffset, 0);
            var expiryYearCutoff = (short)(hijriNow.Month >= 12 ? hijriNow.Year + 1 : hijriNow.Year);
            var expiringArchives = await db.CorrespondenceArchiveRecords
                .AsNoTracking()
                .Include(ar => ar.Correspondence)
                .Include(ar => ar.ArchiveBox)
                .Where(ar => !ar.IsDisposed && ar.RetentionExpiryHijriYear <= expiryYearCutoff)
                .OrderBy(ar => ar.RetentionExpiryHijriYear)
                .Take(100)
                .ToListAsync(cancellationToken);

            if (expiringArchives.Count > 0)
            {
                var archivistUsers = activeUsers
                    .Where(u => u.RoleCode == RoleCodes.Archivist || u.RoleCode == RoleCodes.DepartmentManager)
                    .ToList();

                var activeUserIdSet = activeUsers.Select(u => u.Id).ToHashSet();

                var recentAlertCutoff = utcNow.AddDays(-7);
                var alreadyNotifiedCorrIds = (await db.NotificationItems
                    .AsNoTracking()
                    .Where(n => n.Category == "DocumentExpiring" && n.CreatedAtUtc >= recentAlertCutoff && n.CorrespondenceId != null)
                    .Select(n => n.CorrespondenceId!.Value)
                    .ToListAsync(cancellationToken))
                    .ToHashSet();

                foreach (var rec in expiringArchives)
                {
                    if (alreadyNotifiedCorrIds.Contains(rec.CorrespondenceId))
                    {
                        continue;
                    }

                    var targets = archivistUsers
                        .Where(u => u.RoleCode == RoleCodes.Archivist || u.DepartmentId == rec.Correspondence.OwnerDepartmentId)
                        .Select(u => u.Id)
                        .Concat(activeUserIdSet.Contains(rec.ArchivedByUserId) ? [rec.ArchivedByUserId] : [])
                        .Distinct()
                        .ToList();

                    foreach (var targetUid in targets)
                    {
                        db.NotificationItems.Add(new NotificationItem(
                            targetUid,
                            rec.CorrespondenceId,
                            "DocumentExpiring",
                            $"قرب انتهاء الحفظ الأرشيفي: {rec.Correspondence.RegistryNumber}",
                            $"الوثيقة ({rec.Correspondence.Subject}) في الصندوق {rec.ArchiveBox.BoxNumber} مقررة للإتلاف عام {rec.RetentionExpiryHijriYear} هـ.",
                            "Warning",
                            utcNow));

                        db.OutboxMessages.Add(new OutboxMessage(utcNow, "DocumentExpiring", JsonSerializer.Serialize(new
                        {
                            TargetUserId = targetUid.ToString(),
                            correspondenceId = rec.CorrespondenceId,
                            registryNumber = rec.Correspondence.RegistryNumber,
                            boxNumber = rec.ArchiveBox.BoxNumber,
                            retentionExpiryHijriYear = rec.RetentionExpiryHijriYear,
                            serverTimestampUtc = utcNowOffset
                        })));
                        expiringNotificationsCount++;
                    }
                }
            }

            // Purge expired StagingBatches older than configured retention AND delete unencrypted temp files (M4-S03)
            var config = scope.ServiceProvider.GetService(typeof(Microsoft.Extensions.Configuration.IConfiguration)) as Microsoft.Extensions.Configuration.IConfiguration;
            var configuredStaging = config?["Vault:StagingRootPath"];
            var stagingRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredStaging)
                ? Path.Combine(AppContext.BaseDirectory, "AppData", "Staging")
                : configuredStaging);
            var stagingRootSep = stagingRoot.EndsWith(Path.DirectorySeparatorChar) ? stagingRoot : stagingRoot + Path.DirectorySeparatorChar;

            var expiredBatches = await db.StagingBatches
                .Where(b => b.StatusAr == "مفتوحة" && b.ExpiresAtUtc <= utcNow)
                .ToListAsync(cancellationToken);

            expiredBatchesCount = expiredBatches.Count;
            foreach (var batch in expiredBatches)
            {
                batch.SoftDelete(utcNow, Guid.Empty);
                try
                {
                    var batchDir = Path.GetFullPath(Path.Combine(stagingRoot, batch.Id.ToString("N")));
                    if (batchDir.StartsWith(stagingRootSep, StringComparison.OrdinalIgnoreCase) && Directory.Exists(batchDir))
                    {
                        Directory.Delete(batchDir, recursive: true);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to delete expired staging directory for batch {BatchId}", batch.Id);
                }
            }

            var totalItems = processedCount + warningsCount + expiringNotificationsCount + expiredBatchesCount;
            run.Complete(clock.UtcNow.UtcDateTime, "Succeeded", totalItems,
                $"تمت معالجة {processedCount} تصعيد SLA و{warningsCount} تحذير اقتراب و{expiringNotificationsCount} تنبيه أرشيف و{expiredBatchesCount} دفعة منتهية.");
            await db.SaveChangesAsync(cancellationToken);

            return processedCount;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SlaEscalationJob failed.");
            try
            {
                db.ChangeTracker.Clear();
                var failedRun = new ScheduledJobRun("SlaEscalationJob", utcNow);
                failedRun.Complete(clock.UtcNow.UtcDateTime, "Failed", 0, "فشلت دورة فحص المهل والتصعيد. راجع سجلات الخادم.");
                db.ScheduledJobRuns.Add(failedRun);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception saveEx)
            {
                _logger.LogWarning(saveEx, "Failed to record Failed ScheduledJobRun entry.");
            }
            throw;
        }
    }
}
