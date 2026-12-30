using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize]
public sealed class DashboardController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly ICurrentUserService _currentUser;
    private readonly IHijriClockService _hijriClock;

    public DashboardController(
        TarasolDbContext db,
        ICorrespondenceVisibilityFilter visibility,
        ICurrentUserService currentUser,
        IHijriClockService hijriClock)
    {
        _db = db;
        _visibility = visibility;
        _currentUser = currentUser;
        _hijriClock = hijriClock;
    }

    public sealed record StatusBreakdownItem(CorrespondenceStatus Status, string LabelAr, int Count);
    public sealed record DepartmentPerfItem(Guid DepartmentId, string DepartmentNameAr, int TotalCount, int SettledCount, int OverdueCount);
    public sealed record DashboardSummaryDto(
        int TotalVisible,
        int InboundCount,
        int OutboundCount,
        int InternalCount,
        int OverdueCount,
        int PendingReplyCount,
        int LockedCount,
        int SettledCount,
        int UnreadCount,
        short ActiveHijriYear,
        string TodayHijriDate,
        DateTimeOffset ServerUtcNow,
        IReadOnlyList<StatusBreakdownItem> StatusBreakdown,
        IReadOnlyList<DepartmentPerfItem> DepartmentPerformance);

    [HttpGet("summary")]
    [AuthorizePermission("Inbox.Read")]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var (activeYear, todayHijri, serverUtcOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var nowUtc = serverUtcOffset.UtcDateTime;

        var visible = await _visibility.ApplyVisibilityFilterAsync(_db.Correspondences.AsNoTracking(), cancellationToken);
        var yearScope = visible.Where(c => c.HijriYear == activeYear);

        var total = await yearScope.CountAsync(cancellationToken);
        var inbound = await yearScope.CountAsync(c => c.Direction == CorrespondenceDirection.Inbound, cancellationToken);
        var outbound = await yearScope.CountAsync(c => c.Direction == CorrespondenceDirection.Outbound, cancellationToken);
        var intern = await yearScope.CountAsync(c => c.Direction == CorrespondenceDirection.Internal, cancellationToken);
        var overdue = await yearScope.CountAsync(c => !c.IsSettled && c.DueDateUtc.HasValue && c.DueDateUtc.Value < nowUtc, cancellationToken);
        var pendingReply = await yearScope.CountAsync(c => c.NeedsReply && !c.IsSettled, cancellationToken);
        var locked = await yearScope.CountAsync(c => c.IsRoutingLocked, cancellationToken);
        var settled = await yearScope.CountAsync(c => c.IsSettled, cancellationToken);
        var unread = await yearScope.CountAsync(c => !c.ReadReceipts.Any(r => r.UserId == userId), cancellationToken);

        var byStatusRaw = await yearScope
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var statusLabels = new Dictionary<CorrespondenceStatus, string>
        {
            [CorrespondenceStatus.Registered] = "مسجلة",
            [CorrespondenceStatus.UnderStudy] = "قيد الدراسة",
            [CorrespondenceStatus.Routed] = "محالة",
            [CorrespondenceStatus.Replied] = "تم الرد",
            [CorrespondenceStatus.Delivered] = "مسلّمة",
            [CorrespondenceStatus.Settled] = "مسددة",
            [CorrespondenceStatus.Archived] = "مؤرشفة",
            [CorrespondenceStatus.Closed] = "مغلقة"
        };

        var statusBreakdown = byStatusRaw
            .Select(x => new StatusBreakdownItem(x.Status, statusLabels.GetValueOrDefault(x.Status, x.Status.ToString()), x.Count))
            .ToList();

        var deptPerfRows = await yearScope
            .Select(c => new
            {
                c.OwnerDepartmentId,
                DeptName = c.OwnerDepartment.NameAr,
                c.IsSettled,
                IsOverdue = !c.IsSettled && c.DueDateUtc != null && c.DueDateUtc < nowUtc
            })
            .GroupBy(x => new { x.OwnerDepartmentId, x.DeptName })
            .Select(g => new
            {
                g.Key.OwnerDepartmentId,
                g.Key.DeptName,
                TotalCount = g.Count(),
                SettledCount = g.Sum(x => x.IsSettled ? 1 : 0),
                OverdueCount = g.Sum(x => x.IsOverdue ? 1 : 0)
            })
            .OrderByDescending(d => d.TotalCount)
            .Take(8)
            .ToListAsync(cancellationToken);

        var deptPerfRaw = deptPerfRows
            .Select(d => new DepartmentPerfItem(d.OwnerDepartmentId, d.DeptName, d.TotalCount, d.SettledCount, d.OverdueCount))
            .ToList();

        return Ok(new DashboardSummaryDto(
            total, inbound, outbound, intern, overdue, pendingReply, locked, settled, unread,
            activeYear, todayHijri, serverUtcOffset, statusBreakdown, deptPerfRaw));
    }

    public sealed record ActivitySeriesPointDto(
        string LabelAr,
        int InboundCount,
        int OutboundCount,
        int InternalCount,
        int TotalCount,
        DateTime? FromUtc,
        DateTime? ToUtc,
        int? HijriMonth);

    public sealed record ActivitySeriesResponseDto(
        string Period,
        short HijriYear,
        IReadOnlyList<ActivitySeriesPointDto> Points);

    [HttpGet("activity-series")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(ActivitySeriesResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ActivitySeriesResponseDto>> GetActivitySeries(
        [FromQuery] string period = "6M",
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(period) ? "6M" : period.Trim();
        var (activeYear, _, serverUtcOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var nowUtc = serverUtcOffset.UtcDateTime;
        var visible = await _visibility.ApplyVisibilityFilterAsync(_db.Correspondences.AsNoTracking(), cancellationToken);

        if (string.Equals(normalized, "Year", StringComparison.OrdinalIgnoreCase))
        {
            string[] hijriMonths =
            [
                "محرم", "صفر", "ربيع 1", "ربيع 2", "جمادى 1", "جمادى 2",
                "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة"
            ];

            var yearItems = await visible
                .Where(c => c.HijriYear == activeYear)
                .Select(c => new { c.RegisteredHijriDate, c.Direction, c.RegisteredAtUtc })
                .ToListAsync(cancellationToken);

            var inbound = new int[12];
            var outbound = new int[12];
            var intern = new int[12];
            var minDt = new DateTime?[12];
            var maxDt = new DateTime?[12];

            foreach (var item in yearItems)
            {
                var monthIdx = ParseHijriMonthIndex(item.RegisteredHijriDate);
                if (monthIdx is < 0 or > 11) continue;
                switch (item.Direction)
                {
                    case CorrespondenceDirection.Inbound: inbound[monthIdx]++; break;
                    case CorrespondenceDirection.Outbound: outbound[monthIdx]++; break;
                    default: intern[monthIdx]++; break;
                }
                if (minDt[monthIdx] is null || item.RegisteredAtUtc < minDt[monthIdx]) minDt[monthIdx] = item.RegisteredAtUtc;
                if (maxDt[monthIdx] is null || item.RegisteredAtUtc > maxDt[monthIdx]) maxDt[monthIdx] = item.RegisteredAtUtc;
            }

            var points = Enumerable.Range(0, 12).Select(m => new ActivitySeriesPointDto(
                hijriMonths[m],
                inbound[m],
                outbound[m],
                intern[m],
                inbound[m] + outbound[m] + intern[m],
                minDt[m]?.Date,
                maxDt[m]?.Date.AddDays(1),
                m + 1)).ToList();

            return Ok(new ActivitySeriesResponseDto("Year", activeYear, points));
        }

        if (string.Equals(normalized, "30D", StringComparison.OrdinalIgnoreCase))
        {
            var endExclusive = nowUtc.Date.AddDays(1);
            var startDate = endExclusive.AddDays(-28);
            var bucketStartDates = new[] { endExclusive.AddDays(-30), endExclusive.AddDays(-21), endExclusive.AddDays(-14), endExclusive.AddDays(-7) };
            var bucketEnds = new[] { endExclusive.AddDays(-21), endExclusive.AddDays(-14), endExclusive.AddDays(-7), endExclusive };
            var labels = new[] { "الأسبوع 1", "الأسبوع 2", "الأسبوع 3", "الأسبوع 4" };

            var recentItems = await visible
                .Where(c => c.RegisteredAtUtc >= bucketStartDates[0] && c.RegisteredAtUtc < endExclusive)
                .Select(c => new { c.RegisteredAtUtc, c.Direction })
                .ToListAsync(cancellationToken);

            var points = new List<ActivitySeriesPointDto>(4);
            for (var i = 0; i < 4; i++)
            {
                var from = bucketStartDates[i];
                var to = bucketEnds[i];
                var inCount = 0;
                var outCount = 0;
                var intCount = 0;
                foreach (var item in recentItems)
                {
                    if (item.RegisteredAtUtc >= from && item.RegisteredAtUtc < to)
                    {
                        switch (item.Direction)
                        {
                            case CorrespondenceDirection.Inbound: inCount++; break;
                            case CorrespondenceDirection.Outbound: outCount++; break;
                            default: intCount++; break;
                        }
                    }
                }
                points.Add(new ActivitySeriesPointDto(labels[i], inCount, outCount, intCount, inCount + outCount + intCount, from, to, null));
            }

            return Ok(new ActivitySeriesResponseDto("30D", activeYear, points));
        }

        // Default "6M": 6 monthly buckets ending at current server month
        var currentMonthStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var sixMonthsStart = currentMonthStart.AddMonths(-5);
        var nextMonthStart = currentMonthStart.AddMonths(1);

        var sixMonthItems = await visible
            .Where(c => c.RegisteredAtUtc >= sixMonthsStart && c.RegisteredAtUtc < nextMonthStart)
            .Select(c => new { c.RegisteredAtUtc, c.Direction })
            .ToListAsync(cancellationToken);

        var sixPoints = new List<ActivitySeriesPointDto>(6);
        for (var i = 0; i < 6; i++)
        {
            var mStart = sixMonthsStart.AddMonths(i);
            var mEnd = mStart.AddMonths(1);
            var inCount = 0;
            var outCount = 0;
            var intCount = 0;
            foreach (var item in sixMonthItems)
            {
                if (item.RegisteredAtUtc >= mStart && item.RegisteredAtUtc < mEnd)
                {
                    switch (item.Direction)
                    {
                        case CorrespondenceDirection.Inbound: inCount++; break;
                        case CorrespondenceDirection.Outbound: outCount++; break;
                        default: intCount++; break;
                    }
                }
            }
            sixPoints.Add(new ActivitySeriesPointDto(
                mStart.ToString("yyyy/MM"),
                inCount, outCount, intCount,
                inCount + outCount + intCount,
                mStart, mEnd, null));
        }

        return Ok(new ActivitySeriesResponseDto("6M", activeYear, sixPoints));
    }

    private static int ParseHijriMonthIndex(string? hijriDate)
    {
        if (string.IsNullOrWhiteSpace(hijriDate)) return -1;
        var parts = hijriDate.Split('-', '/');
        if (parts.Length >= 2 && int.TryParse(parts[1], out var m))
        {
            return m - 1;
        }
        return -1;
    }
}

[ApiController]
[Route("api/analytics")]
[Authorize]
public sealed class AnalyticsController : ControllerBase
{
    private readonly IDapperReadDbConnection _dapper;
    private readonly ICurrentUserService _currentUser;

    public AnalyticsController(IDapperReadDbConnection dapper, ICurrentUserService currentUser)
    {
        _dapper = dapper;
        _currentUser = currentUser;
    }

    public sealed record SlaAnalyticsRow(Guid DepartmentId, string DepartmentNameAr, int TotalCount, int OverdueCount, int AvgElapsedHours);

    [HttpGet("sla")]
    [AuthorizePermission("Reports.Read")]
    public async Task<ActionResult<IReadOnlyList<SlaAnalyticsRow>>> GetSlaAnalytics([FromQuery] short? hijriYear, CancellationToken cancellationToken)
    {
        var scopeLevel = _currentUser.RlsScopeLevel;
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        var secId = _currentUser.SectionId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var userId = _currentUser.UserId ?? Guid.Empty;
        var clearance = _currentUser.ClearanceLevel;
        if (!_currentUser.IsAuthenticated || userId == Guid.Empty)
        {
            return Ok(Array.Empty<SlaAnalyticsRow>());
        }

        var rows = await _dapper.QueryAsync<SlaAnalyticsRow>(
            """
            ;WITH VisibleDepts AS (
                SELECT Id FROM [iam].[Departments] WHERE Id = @DeptId AND IsDeleted = 0
                UNION ALL
                SELECT d.Id FROM [iam].[Departments] d
                INNER JOIN VisibleDepts vd ON d.ParentDepartmentId = vd.Id
                WHERE d.IsDeleted = 0
            ),
            ActiveDelegations AS (
                SELECT d.DelegatorUserId, d.DepartmentId, u.EmployeeId AS DelegatorEmpId
                FROM [core].[AuthorityDelegations] d
                INNER JOIN [iam].[Users] u ON u.Id = d.DelegatorUserId AND u.IsActive = 1 AND u.IsDeleted = 0
                INNER JOIN [iam].[Employees] e ON e.Id = u.EmployeeId AND e.IsActive = 1 AND e.IsDeleted = 0
                WHERE d.DelegateUserId = @UserId
                  AND d.IsDeleted = 0
                  AND d.IsCancelled = 0
                  AND d.IncludesRoutingReply = 1
                  AND d.StartDateUtc <= SYSUTCDATETIME()
                  AND d.EndDateUtc >= SYSUTCDATETIME()
            )
            SELECT m.OwnerDepartmentId AS DepartmentId,
                   m.DepartmentNameAr,
                   COUNT(1) AS TotalCount,
                   SUM(m.IsOverdue) AS OverdueCount,
                   ISNULL(AVG(m.ElapsedHours), 0) AS AvgElapsedHours
            FROM [reports].[vw_SlaComplianceMetrics] m
            INNER JOIN [core].[Correspondences] c ON m.CorrespondenceId = c.Id AND c.IsDeleted = 0
            WHERE m.SecrecyLevel <= @Clearance
              AND (@HijriYear IS NULL OR m.HijriYear = @HijriYear)
              AND (
                  (
                      EXISTS (
                          SELECT 1 FROM [iam].[UserYearAccess] y
                          WHERE y.UserId = @UserId AND y.HijriYear = m.HijriYear AND y.CanRead = 1
                      )
                      AND (
                          @ScopeLevel = 4
                          OR (@ScopeLevel = 3 AND (
                              m.OwnerDepartmentId IN (SELECT Id FROM VisibleDepts)
                              OR c.AssignedEmployeeId = @EmpId
                              OR c.RegisteredByUserId = @UserId
                              OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = c.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId IN (SELECT Id FROM VisibleDepts) OR r.ToEmployeeId = @EmpId))
                          ))
                          OR (@ScopeLevel = 2 AND (
                              m.OwnerDepartmentId = @DeptId
                              OR c.AssignedEmployeeId = @EmpId
                              OR c.RegisteredByUserId = @UserId
                              OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = c.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId = @DeptId OR r.ToEmployeeId = @EmpId))
                          ))
                          OR (@ScopeLevel = 1 AND (
                              (m.OwnerDepartmentId = @DeptId AND c.OwnerSectionId = @SecId)
                              OR c.AssignedEmployeeId = @EmpId
                              OR c.RegisteredByUserId = @UserId
                              OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = c.Id AND r.IsDeleted = 0 AND (r.ToSectionId = @SecId OR r.ToEmployeeId = @EmpId))
                          ))
                      )
                  )
                  OR EXISTS (
                      SELECT 1 FROM ActiveDelegations ad
                      INNER JOIN [iam].[UserYearAccess] dy ON dy.UserId = ad.DelegatorUserId AND dy.HijriYear = m.HijriYear AND dy.CanRead = 1
                      WHERE m.OwnerDepartmentId = ad.DepartmentId
                         OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = c.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId = ad.DepartmentId OR (r.ToEmployeeId = ad.DelegatorEmpId AND r.ToDepartmentId = ad.DepartmentId)))
                  )
              )
            GROUP BY m.OwnerDepartmentId, m.DepartmentNameAr
            ORDER BY TotalCount DESC;
            """,
            new { Clearance = clearance, HijriYear = hijriYear, ScopeLevel = scopeLevel, DeptId = deptId, SecId = secId, EmpId = empId, UserId = userId },
            cancellationToken);

        return Ok(rows);
    }
}
