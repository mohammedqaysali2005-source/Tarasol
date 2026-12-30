using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Workers;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/audit")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AuditController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;

    public AuditController(TarasolDbContext db, ICurrentUserService currentUser, IServerClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    [HttpGet("logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] string? entityName, [FromQuery] string? actionType, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var q = _db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entityName)) q = q.Where(a => a.EntityName == entityName);
        if (!string.IsNullOrWhiteSpace(actionType)) q = q.Where(a => a.ActionType == actionType);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderByDescending(a => a.OccurredAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(new { items, totalCount = total, page, pageSize });
    }

    [HttpGet("login-logs")]
    public async Task<IActionResult> GetLoginLogs([FromQuery] bool? succeeded, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var q = _db.LoginLogs.AsNoTracking();
        if (succeeded.HasValue) q = q.Where(l => l.Succeeded == succeeded.Value);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderByDescending(l => l.OccurredAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(new { items, totalCount = total, page, pageSize });
    }

    public sealed record DailyLoginStatsDto(string DateUtc, int SuccessCount, int FailedCount, int LockedOutCount);

    [HttpGet("login-stats")]
    public async Task<ActionResult<IReadOnlyList<DailyLoginStatsDto>>> GetLoginStats([FromQuery] int days = 7, CancellationToken cancellationToken = default)
        => Ok(await QueryLoginStatsAsync(_db, days, cancellationToken));

    internal static async Task<IReadOnlyList<DailyLoginStatsDto>> QueryLoginStatsAsync(
        TarasolDbContext db,
        int days,
        CancellationToken cancellationToken)
    {
        days = Math.Clamp(days, 1, 90);
        var sinceUtc = DateTime.UtcNow.Date.AddDays(-(days - 1));
        var logs = await db.LoginLogs
            .AsNoTracking()
            .Where(l => l.OccurredAtUtc >= sinceUtc)
            .Select(l => new { l.OccurredAtUtc, l.Succeeded, l.FailureReason })
            .ToListAsync(cancellationToken);

        var grouped = logs
            .GroupBy(l => l.OccurredAtUtc.Date)
            .ToDictionary(g => g.Key, g => new
            {
                Success = g.Count(x => x.Succeeded),
                Failed = g.Count(x => !x.Succeeded),
                Locked = g.Count(x => !x.Succeeded && x.FailureReason != null && (x.FailureReason.Contains("قفل") || x.FailureReason.Contains("5")))
            });

        var result = new List<DailyLoginStatsDto>(days);
        for (var i = 0; i < days; i++)
        {
            var d = sinceUtc.AddDays(i);
            grouped.TryGetValue(d, out var entry);
            result.Add(new DailyLoginStatsDto(
                d.ToString("yyyy-MM-dd"),
                entry?.Success ?? 0,
                entry?.Failed ?? 0,
                entry?.Locked ?? 0));
        }
        return result;
    }

    [HttpGet("print-logs")]
    public async Task<IActionResult> GetPrintLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await _db.DocumentPrintLogs.CountAsync(cancellationToken);
        var items = await _db.DocumentPrintLogs.AsNoTracking().OrderByDescending(p => p.PrintedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(new { items, totalCount = total, page, pageSize });
    }

    public sealed record ForensicUserSummaryDto(
        Guid UserId,
        string Username,
        string FullNameAr,
        string EmployeeNumber,
        string DepartmentNameAr,
        string? SectionNameAr,
        string JobTitleAr,
        string ForensicTraceCode,
        bool IsActive,
        DateTimeOffset? LastLoginAtUtc);

    public sealed record ForensicPrintLogDto(
        Guid Id,
        DateTimeOffset PrintedAtUtc,
        string Username,
        string ReportCode,
        Guid? CorrespondenceId,
        string OutputFormat,
        string WatermarkText,
        string SignatureHmac);

    public sealed record ForensicAttachmentAccessDto(
        Guid Id,
        DateTimeOffset OccurredAtUtc,
        string Username,
        string ForensicTraceCode,
        Guid AttachmentId,
        Guid CorrespondenceId,
        string ActionType,
        string TraceEventCode,
        string DeliveredSha256,
        string OriginalSha256,
        string? IpAddress);

    public sealed record ForensicTraceReportDto(
        string Query,
        ForensicUserSummaryDto? MatchedUser,
        IReadOnlyList<ForensicPrintLogDto> RecentPrintLogs,
        IReadOnlyList<ForensicAttachmentAccessDto> RecentAttachmentAccessLogs);

    [HttpGet("forensic-trace")]
    [ProducesResponseType(typeof(ForensicTraceReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ForensicTraceReportDto>> ForensicTrace([FromQuery] string? code, CancellationToken cancellationToken = default)
    {
        var q = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            return Ok(new ForensicTraceReportDto(string.Empty, null, [], []));
        }

        var qUpper = q.ToUpperInvariant();

        var qLower = q.ToLowerInvariant();
        var allowPartialWatermark = q.Length >= 4;

        var matchedUser = await _db.Users
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .Include(u => u.Employee).ThenInclude(e => e.Section)
            .Where(u => u.ForensicTraceCode == qUpper
                        || u.Username == qLower
                        || u.Employee.EmployeeNumber == q)
            .OrderByDescending(u => u.IsActive)
            .Select(u => new ForensicUserSummaryDto(
                u.Id,
                u.Username,
                u.Employee.FullNameAr,
                u.Employee.EmployeeNumber,
                u.Employee.Department.NameAr,
                u.Employee.Section != null ? u.Employee.Section.NameAr : null,
                u.Employee.JobTitleAr,
                u.ForensicTraceCode,
                u.IsActive,
                u.LastLoginAtUtc.HasValue ? new DateTimeOffset(u.LastLoginAtUtc.Value, TimeSpan.Zero) : null))
            .FirstOrDefaultAsync(cancellationToken);

        var matchingAttLogs = await _db.AttachmentAccessLogs
            .AsNoTracking()
            .Where(a => a.ForensicTraceCode == qUpper
                        || a.TraceEventCode == qUpper
                        || a.DeliveredSha256 == qUpper
                        || a.OriginalSha256 == qUpper
                        || (matchedUser != null && a.UserId == matchedUser.UserId))
            .OrderByDescending(a => a.OccurredAtUtc)
            .Take(50)
            .Select(a => new ForensicAttachmentAccessDto(
                a.Id,
                new DateTimeOffset(a.OccurredAtUtc, TimeSpan.Zero),
                a.Username,
                a.ForensicTraceCode,
                a.AttachmentId,
                a.CorrespondenceId,
                a.ActionType,
                a.TraceEventCode,
                a.DeliveredSha256,
                a.OriginalSha256,
                a.IpAddress))
            .ToListAsync(cancellationToken);

        var matchingPrintLogs = await _db.DocumentPrintLogs
            .AsNoTracking()
            .Where(p => p.SignatureHmac == qUpper
                        || (allowPartialWatermark && p.WatermarkText.Contains(q))
                        || p.ReportCode == qUpper
                        || (matchedUser != null && p.UserId == matchedUser.UserId))
            .OrderByDescending(p => p.PrintedAtUtc)
            .Take(50)
            .Select(p => new ForensicPrintLogDto(
                p.Id,
                new DateTimeOffset(p.PrintedAtUtc, TimeSpan.Zero),
                p.Username,
                p.ReportCode,
                p.CorrespondenceId,
                p.OutputFormat,
                p.WatermarkText,
                p.SignatureHmac))
            .ToListAsync(cancellationToken);

        if (matchedUser is null)
        {
            var resolvedUserId = matchingAttLogs.Count > 0
                ? await _db.AttachmentAccessLogs.AsNoTracking()
                    .Where(a => a.Id == matchingAttLogs[0].Id)
                    .Select(a => (Guid?)a.UserId)
                    .FirstOrDefaultAsync(cancellationToken)
                : await _db.DocumentPrintLogs.AsNoTracking()
                    .Where(p => p.SignatureHmac == qUpper || (allowPartialWatermark && p.WatermarkText.Contains(q)))
                    .Select(p => (Guid?)p.UserId)
                    .FirstOrDefaultAsync(cancellationToken);

            if (resolvedUserId.HasValue && resolvedUserId.Value != Guid.Empty)
            {
                matchedUser = await _db.Users
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Include(u => u.Employee).ThenInclude(e => e.Department)
                    .Include(u => u.Employee).ThenInclude(e => e.Section)
                    .Where(u => u.Id == resolvedUserId.Value)
                    .Select(u => new ForensicUserSummaryDto(
                        u.Id,
                        u.Username,
                        u.Employee.FullNameAr,
                        u.Employee.EmployeeNumber,
                        u.Employee.Department.NameAr,
                        u.Employee.Section != null ? u.Employee.Section.NameAr : null,
                        u.Employee.JobTitleAr,
                        u.ForensicTraceCode,
                        u.IsActive,
                        u.LastLoginAtUtc.HasValue ? new DateTimeOffset(u.LastLoginAtUtc.Value, TimeSpan.Zero) : null))
                    .FirstOrDefaultAsync(cancellationToken);
            }
        }

        _db.AuditLogs.Add(new Domain.Entities.Audit.AuditLog(
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId,
            _currentUser.Username,
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "ForensicTraceQuery",
            "ForensicTrace",
            q.Length > 80 ? q[..80] : q,
            null,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                matchedUser = matchedUser?.Username,
                printMatches = matchingPrintLogs.Count,
                attachmentMatches = matchingAttLogs.Count
            }),
            null,
            "استعلام تقصّي جنائي عن رمز تسريب"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new ForensicTraceReportDto(q, matchedUser, matchingPrintLogs, matchingAttLogs));
    }
}

[ApiController]
[Route("api/ops")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class OpsController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly SlaEscalationHostedService _slaWorker;
    private readonly IBackupRunnerService _backupRunner;
    private readonly ICurrentUserService _currentUser;
    private readonly IConfiguration _configuration;

    public OpsController(
        TarasolDbContext db,
        SlaEscalationHostedService slaWorker,
        IBackupRunnerService backupRunner,
        ICurrentUserService currentUser,
        IConfiguration configuration)
    {
        _db = db;
        _slaWorker = slaWorker;
        _backupRunner = backupRunner;
        _currentUser = currentUser;
        _configuration = configuration;
    }

    public sealed record RunBackupRequest(string? JobType = "FULL");

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
    {
        var utcNow = DateTime.UtcNow;
        var activeSessions = await _db.UserSessions.CountAsync(s => !s.IsRevoked && s.RefreshTokenExpiresAtUtc > utcNow, cancellationToken);
        var pendingOutbox = await _db.OutboxMessages.CountAsync(o => o.ProcessedAtUtc == null, cancellationToken);
        var failedLogins24h = await _db.LoginLogs.CountAsync(l => !l.Succeeded && l.OccurredAtUtc >= utcNow.AddHours(-24), cancellationToken);
        var recentJobs = await _db.ScheduledJobRuns.AsNoTracking().OrderByDescending(j => j.StartedAtUtc).Take(10).ToListAsync(cancellationToken);
        var rawBackups = await _db.BackupJobLogs.AsNoTracking().OrderByDescending(b => b.StartedAtUtc).Take(10).ToListAsync(cancellationToken);

        var recentBackups = rawBackups.Select(b => new
        {
            b.Id,
            b.BackupType,
            b.StartedAtUtc,
            b.DestinationPath,
            b.Sha256Hash,
            b.ErrorMessage,
            sizeMb = b.FileSizeBytes.HasValue ? Math.Round(b.FileSizeBytes.Value / (1024.0 * 1024), 2) : (double?)null,
            verificationStatus = b.VerifyOnlySucceeded ? "RESTORE VERIFYONLY ✓" : b.Status
        }).ToList();

        var vaultPath = _configuration["Vault:RootPath"] ?? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault");
        var probePath = Directory.Exists(vaultPath) ? vaultPath : AppContext.BaseDirectory;
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(probePath))!);
        var usedPercent = drive.TotalSize > 0
            ? Math.Round((double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize * 100.0, 2)
            : 0;

        return Ok(new
        {
            activeSessions,
            pendingOutbox,
            failedLogins24h,
            diskUsedPercent = usedPercent,
            diskFreeGb = Math.Round(drive.AvailableFreeSpace / (1024.0 * 1024 * 1024), 2),
            recentJobs,
            recentBackups
        });
    }

    [HttpPost("jobs/sla-run")]
    public async Task<IActionResult> TriggerSlaCycle(CancellationToken cancellationToken)
    {
        var count = await _slaWorker.RunEscalationCycleAsync(cancellationToken);
        return Ok(new { escalatedCount = count });
    }

    [HttpGet("login-activity")]
    [ProducesResponseType(typeof(IReadOnlyList<AuditController.DailyLoginStatsDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AuditController.DailyLoginStatsDto>>> GetLoginActivity([FromQuery] int days = 7, CancellationToken cancellationToken = default)
        => Ok(await AuditController.QueryLoginStatsAsync(_db, days, cancellationToken));

    [HttpPost("backups/run")]
    public async Task<IActionResult> TriggerUnifiedBackup([FromBody] RunBackupRequest? request = null, CancellationToken cancellationToken = default)
    {
        var result = await _backupRunner.RunUnifiedBackupAsync(request?.JobType ?? "FULL", _currentUser.UserId, cancellationToken);
        if (!result.Succeeded)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, result);
        }
        return Ok(result);
    }
}
