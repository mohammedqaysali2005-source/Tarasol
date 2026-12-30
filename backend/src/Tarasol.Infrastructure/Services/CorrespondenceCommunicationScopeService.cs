using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

public sealed class CorrespondenceCommunicationScopeService : ICorrespondenceCommunicationScopeService
{
    private readonly TarasolDbContext _db;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly IHijriClockService _hijriClock;

    public CorrespondenceCommunicationScopeService(
        TarasolDbContext db,
        ICorrespondenceVisibilityFilter visibility,
        IHijriClockService hijriClock)
    {
        _db = db;
        _visibility = visibility;
        _hijriClock = hijriClock;
    }

    public async Task<IReadOnlyList<AllowedNotifyPeerDto>> GetAllowedPeersAsync(
        Guid correspondenceId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var corr = await _db.Correspondences
            .AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new { c.Id, c.RegisteredByUserId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);

        var currentUser = await _db.Users
            .AsNoTracking()
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Id == currentUserId && u.IsActive, cancellationToken)
            ?? throw new UnauthorizedAccessException();

        var isDeptManager = currentUser.RoleTemplate.Code is RoleCodes.DepartmentManager or RoleCodes.ExecutiveLeadership ||
            await _db.Departments.AsNoTracking().AnyAsync(d => d.Id == currentUser.Employee.DepartmentId && d.ManagerEmployeeId == currentUser.EmployeeId, cancellationToken);

        var routings = await _db.CorrespondenceRoutings
            .AsNoTracking()
            .Where(r => r.CorrespondenceId == correspondenceId)
            .OrderBy(r => r.SequenceOrder)
            .Select(r => new ScopedRoutingHop(r.Id, r.SequenceOrder, r.FromUserId, r.FromDepartmentId, r.ToDepartmentId, r.ToEmployeeId))
            .ToListAsync(cancellationToken);

        var eligibleUsers = await _db.Users
            .AsNoTracking()
            .Where(u => u.IsActive && !u.ExcludeFromInboxes)
            .Select(u => new
            {
                u.Id,
                u.EmployeeId,
                u.Employee.FullNameAr,
                u.Employee.DepartmentId,
                DepartmentNameAr = u.Employee.Department.NameAr,
                RoleCode = u.RoleTemplate.Code
            })
            .ToListAsync(cancellationToken);

        var eligibleIds = eligibleUsers.Select(u => u.Id).ToHashSet();
        var employeeToUserMap = eligibleUsers
            .GroupBy(u => u.EmployeeId)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var departments = await _db.Departments
            .AsNoTracking()
            .Where(d => d.IsActive)
            .Select(d => new { d.Id, d.ManagerEmployeeId })
            .ToListAsync(cancellationToken);

        var deptMgrUserMap = new Dictionary<Guid, Guid>();
        foreach (var d in departments)
        {
            if (d.ManagerEmployeeId.HasValue && employeeToUserMap.TryGetValue(d.ManagerEmployeeId.Value, out var mgrUid))
            {
                deptMgrUserMap[d.Id] = mgrUid;
            }
            else
            {
                var fallbackMgr = eligibleUsers.FirstOrDefault(u => u.DepartmentId == d.Id && u.RoleCode == RoleCodes.DepartmentManager);
                if (fallbackMgr is not null)
                {
                    deptMgrUserMap[d.Id] = fallbackMgr.Id;
                }
            }
        }

        var allowed = CorrespondenceCommunicationPolicy.ComputeAllowedPeerIds(
            currentUserId,
            currentUser.EmployeeId,
            currentUser.Employee.DepartmentId,
            isDeptManager,
            corr.RegisteredByUserId,
            routings,
            employeeToUserMap,
            deptMgrUserMap,
            eligibleIds);

        var userLookup = eligibleUsers.ToDictionary(u => u.Id);
        return allowed
            .Where(p => userLookup.ContainsKey(p.UserId))
            .Select(p =>
            {
                var info = userLookup[p.UserId];
                return new AllowedNotifyPeerDto(p.UserId, info.FullNameAr, info.DepartmentNameAr, p.RelationLabelAr);
            })
            .ToList();
    }

    public async Task<ScopedNotificationResultDto> SendScopedPeerNotificationAsync(
        Guid correspondenceId,
        Guid actorUserId,
        Guid targetUserId,
        Guid? relatedRoutingId,
        string messageAr,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageAr))
        {
            throw new DomainRuleException("BR-COMM-EMPTY", "نص الإشعار أو الرسالة مطلوب.");
        }

        var enabledSetting = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Workflow:EnableScopedManagerNotifications")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.Equals(enabledSetting, "false", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleException("BR-COMM-DISABLED", "تم تعطيل إشعارات المتابعة المقيّدة من إعدادات النظام.");
        }

        var allowedPeers = await GetAllowedPeersAsync(correspondenceId, actorUserId, cancellationToken);
        CorrespondenceCommunicationPolicy.EnsurePeerAllowed(
            targetUserId,
            allowedPeers.Select(p => p.UserId).ToHashSet());

        var targetPeer = allowedPeers.First(p => p.UserId == targetUserId);

        var actor = await _db.Users
            .AsNoTracking()
            .Include(u => u.Employee)
            .FirstAsync(u => u.Id == actorUserId, cancellationToken);

        var corr = await _db.Correspondences
            .AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new { c.Id, c.RegistryNumber, c.Subject })
            .FirstAsync(cancellationToken);

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;

        if (relatedRoutingId.HasValue)
        {
            var routingValid = await _db.CorrespondenceRoutings
                .AsNoTracking()
                .AnyAsync(r => r.Id == relatedRoutingId.Value && r.CorrespondenceId == correspondenceId, cancellationToken);
            if (!routingValid)
            {
                throw new DomainRuleException("BR-COMM-ROUTING", "الإحالة المرتبطة غير موجودة أو لا تنتمي لهذه المعاملة.");
            }
        }

        var cleanMsg = messageAr.Trim();
        var note = new CorrespondenceNote(
            correspondenceId,
            actorUserId,
            actor.Employee.DepartmentId,
            $"[إشعار إلى: {targetPeer.FullNameAr}] {cleanMsg}",
            isConfidential: true,
            isOfficialDecision: false,
            utcNow: utcNow,
            targetUserId: targetUserId,
            relatedRoutingId: relatedRoutingId,
            isManagerNotification: true);
        _db.CorrespondenceNotes.Add(note);

        var notif = new NotificationItem(
            targetUserId,
            correspondenceId,
            "ReplyPosted",
            $"إشعار متابعة على المعاملة {corr.RegistryNumber}",
            $"{actor.Employee.FullNameAr}: {cleanMsg}",
            "Info",
            utcNow);
        _db.NotificationItems.Add(notif);

        _db.CorrespondenceHistoryEntries.Add(new CorrespondenceHistoryEntry(
            correspondenceId,
            utcNow,
            todayHijri,
            actorUserId,
            actor.Employee.FullNameAr,
            "ScopedNotification",
            $"إشعار متابعة مقيّد إلى {targetPeer.FullNameAr} ({targetPeer.RelationLabelAr}): {cleanMsg}"));

        var outboxPayload = JsonSerializer.Serialize(new
        {
            TargetUserId = targetUserId.ToString(),
            correspondenceId,
            registryNumber = corr.RegistryNumber,
            subject = corr.Subject,
            senderUserId = actorUserId,
            senderNameAr = actor.Employee.FullNameAr,
            messageAr = cleanMsg,
            serverTimestampUtc = nowOffset
        });

        _db.OutboxMessages.Add(new OutboxMessage(utcNow, "ReplyPosted", outboxPayload));
        _db.OutboxMessages.Add(new OutboxMessage(utcNow, "InboxCountsChanged", JsonSerializer.Serialize(new
        {
            TargetUserId = targetUserId.ToString(),
            serverTimestampUtc = nowOffset
        })));

        await _db.SaveChangesAsync(cancellationToken);

        return new ScopedNotificationResultDto(
            note.Id,
            notif.Id,
            targetUserId,
            targetPeer.FullNameAr,
            nowOffset,
            $"تم إرسال الإشعار المقيّد إلى {targetPeer.FullNameAr} بنجاح.");
    }
}
