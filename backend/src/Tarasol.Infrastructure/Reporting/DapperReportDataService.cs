using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Services;

namespace Tarasol.Infrastructure.Reporting;

public sealed record OfficialLetterDetail(
    bool IsStandaloneDraft,
    string RegistryNumber,
    string HijriDateText,
    string GregorianDateText,
    string RecipientTitleAr,
    string LetterSubjectAr,
    string LetterBody,
    string SignatureFooterAr,
    string? CustomRightHeader,
    string? CustomLeftHeader,
    string? CustomFooterText,
    bool ShowQrAndBarcode,
    bool RequiresOfficialSeal,
    string? DepartmentNameAr,
    string? SignedQrPayload,
    int AttachmentCount = 0);

public sealed record ReportTabularDataset(
    string ReportCode,
    string TitleAr,
    string GroupNameAr,
    string SubtitleAr,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyDictionary<string, string> SummaryMetrics,
    CorrespondenceCoverDetail? CoverDetail = null,
    OfficialLetterDetail? LetterDetail = null);

public sealed record CorrespondenceCoverDetail(
    Guid Id,
    string RegistryNumber,
    short HijriYear,
    string DirectionAr,
    string ClassificationAr,
    string Subject,
    string? SummaryAr,
    string DepartmentNameAr,
    string? ExternalEntityNameAr,
    string RegisteredHijriDate,
    DateTime RegisteredAtUtc,
    string? DueDateHijri,
    string PriorityAr,
    string SecrecyAr,
    string StatusAr,
    string SignedQrPayload,
    int AttachmentCount);

public sealed class DapperReportDataService
{
    private readonly IDapperReadDbConnection _dapper;
    private readonly ICurrentUserService _currentUser;
    private readonly IHijriClockService? _hijriClock;

    public DapperReportDataService(
        IDapperReadDbConnection dapper,
        ICurrentUserService currentUser,
        IHijriClockService? hijriClock = null)
    {
        _dapper = dapper;
        _currentUser = currentUser;
        _hijriClock = hijriClock;
    }

    private const string VisibleDeptsCte = """
        ;WITH VisibleDepts AS (
            SELECT Id FROM [iam].[Departments] WHERE Id = @UserDeptId AND IsDeleted = 0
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
        """;

    public async Task<ReportTabularDataset> FetchDatasetAsync(
        string reportCode,
        string titleAr,
        string groupNameAr,
        ReportFilterRequest filters,
        CancellationToken ct)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId is null || _currentUser.UserId == Guid.Empty)
        {
            return new ReportTabularDataset(
                reportCode, titleAr, groupNameAr,
                "يتطلب التقرير مصادقة صالحة.",
                ["البيان", "القيمة"], [], new Dictionary<string, string>());
        }

        var clearance = _currentUser.ClearanceLevel;
        var scopeLevel = _currentUser.RlsScopeLevel;
        var userDeptId = _currentUser.DepartmentId ?? Guid.Empty;
        var userSecId = _currentUser.SectionId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var userId = _currentUser.UserId.Value;

        var p = new
        {
            filters.HijriYear,
            FromUtc = filters.FromUtc?.UtcDateTime,
            ToUtc = filters.ToUtc?.UtcDateTime,
            filters.DirectionType,
            filters.Status,
            filters.PriorityLevel,
            filters.DepartmentId,
            filters.ExternalEntityId,
            filters.CorrespondenceId,
            filters.BoxId,
            Clearance = clearance,
            ScopeLevel = scopeLevel,
            UserDeptId = userDeptId,
            UserSecId = userSecId,
            EmpId = empId,
            UserId = userId
        };

        var rlsWhere = """
            v.SecrecyLevel <= @Clearance
            AND (
                (
                    EXISTS (
                        SELECT 1 FROM [iam].[UserYearAccess] y
                        WHERE y.UserId = @UserId AND y.HijriYear = v.HijriYear AND y.CanRead = 1
                    )
                    AND (
                        @ScopeLevel = 4
                        OR (@ScopeLevel = 3 AND (
                            v.OwnerDepartmentId IN (SELECT Id FROM VisibleDepts)
                            OR v.AssignedEmployeeId = @EmpId
                            OR EXISTS (SELECT 1 FROM [core].[Correspondences] c2 WHERE c2.Id = v.Id AND c2.RegisteredByUserId = @UserId)
                            OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = v.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId IN (SELECT Id FROM VisibleDepts) OR r.ToEmployeeId = @EmpId))
                        ))
                        OR (@ScopeLevel = 2 AND (
                            v.OwnerDepartmentId = @UserDeptId
                            OR v.AssignedEmployeeId = @EmpId
                            OR EXISTS (SELECT 1 FROM [core].[Correspondences] c2 WHERE c2.Id = v.Id AND c2.RegisteredByUserId = @UserId)
                            OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = v.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId = @UserDeptId OR r.ToEmployeeId = @EmpId))
                        ))
                        OR (@ScopeLevel = 1 AND (
                            (v.OwnerDepartmentId = @UserDeptId AND v.OwnerSectionId = @UserSecId)
                            OR v.AssignedEmployeeId = @EmpId
                            OR EXISTS (SELECT 1 FROM [core].[Correspondences] c2 WHERE c2.Id = v.Id AND c2.RegisteredByUserId = @UserId)
                            OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = v.Id AND r.IsDeleted = 0 AND (r.ToSectionId = @UserSecId OR r.ToEmployeeId = @EmpId))
                        ))
                    )
                )
                OR EXISTS (
                    SELECT 1 FROM ActiveDelegations ad
                    INNER JOIN [iam].[UserYearAccess] dy ON dy.UserId = ad.DelegatorUserId AND dy.HijriYear = v.HijriYear AND dy.CanRead = 1
                    WHERE v.OwnerDepartmentId = ad.DepartmentId
                       OR EXISTS (SELECT 1 FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = v.Id AND r.IsDeleted = 0 AND (r.ToDepartmentId = ad.DepartmentId OR (r.ToEmployeeId = ad.DelegatorEmpId AND r.ToDepartmentId = ad.DepartmentId)))
                )
            )
            AND (@HijriYear IS NULL OR v.HijriYear = @HijriYear)
            AND (@DepartmentId IS NULL OR v.OwnerDepartmentId = @DepartmentId)
            AND (@DirectionType IS NULL OR v.Direction = @DirectionType)
            AND (@Status IS NULL OR v.Status = @Status)
            AND (@PriorityLevel IS NULL OR v.Priority = @PriorityLevel)
            AND (@FromUtc IS NULL OR v.RegisteredAtUtc >= @FromUtc)
            AND (@ToUtc IS NULL OR v.RegisteredAtUtc <= @ToUtc)
            AND (@ExternalEntityId IS NULL OR v.ExternalEntityId = @ExternalEntityId)
            """;

        switch (reportCode.ToUpperInvariant())
        {
            case "RPT-05":
            case "RPT-27":
                return await FetchArchiveReportAsync(reportCode, titleAr, groupNameAr, filters, p, ct);

            case "RPT-08":
            case "RPT-16":
                return await FetchRoutingTrailReportAsync(reportCode, titleAr, groupNameAr, p, ct);

            case "RPT-15":
                return await FetchPerformanceReportAsync(reportCode, titleAr, groupNameAr, p, ct);

            case "RPT-22":
            case "RPT-23":
            case "RPT-24":
            case "RPT-25":
                return await FetchSingleOrLetterReportAsync(reportCode, titleAr, groupNameAr, filters, p, rlsWhere, ct);

            case "RPT-26":
            case "RPT-28":
                return await FetchGovernanceOrAuditReportAsync(reportCode, titleAr, groupNameAr, p, ct);

            default:
                return await FetchRegisterBasedReportAsync(reportCode, titleAr, groupNameAr, filters, p, rlsWhere, ct);
        }
    }

    private sealed record RegRow(
        Guid Id,
        string RegistryNumber,
        short HijriYear,
        byte Direction,
        string ClassificationAr,
        string Subject,
        byte Status,
        byte Priority,
        byte SecrecyLevel,
        string OwnerDepartmentNameAr,
        string? ExternalEntityNameAr,
        string RegisteredHijriDate,
        DateTime RegisteredAtUtc,
        DateTime? DueDateUtc,
        string? DueDateHijri,
        bool IsRoutingLocked,
        bool NeedsReply,
        bool IsDelivered,
        bool IsSettled,
        int AttachmentCount,
        int RecipientsCount = 0,
        string? RecipientsSummaryAr = null);

    private async Task<ReportTabularDataset> FetchRegisterBasedReportAsync(
        string code, string titleAr, string groupNameAr, ReportFilterRequest filters, object p, string rlsWhere, CancellationToken ct)
    {
        var extraFilter = code.ToUpperInvariant() switch
        {
            "RPT-02" => " AND v.Direction = 1",
            "RPT-03" => " AND v.Direction = 2",
            "RPT-04" => " AND v.Direction = 3",
            "RPT-07" => " AND v.IsDelivered = 1",
            "RPT-09" => " AND v.IsDelivered = 0",
            "RPT-11" => " AND v.IsSettled = 0 AND v.DueDateUtc IS NOT NULL AND v.DueDateUtc < SYSUTCDATETIME()",
            "RPT-12" => " AND v.NeedsReply = 1 AND v.IsSettled = 0",
            "RPT-13" => " AND (v.IsRoutingLocked = 1 OR v.Status IN (2, 3))",
            "RPT-14" => " AND v.IsSettled = 1 AND v.RelatedCorrespondenceId IS NOT NULL",
            "RPT-17" => " AND (@FromUtc IS NOT NULL OR CAST(v.RegisteredAtUtc AS DATE) = CAST(SYSUTCDATETIME() AS DATE))",
            "RPT-18" => " AND (@FromUtc IS NOT NULL OR v.RegisteredAtUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()))",
            "RPT-19" => " AND (@FromUtc IS NOT NULL OR v.RegisteredAtUtc >= DATEADD(DAY, -180, SYSUTCDATETIME()))",
            "RPT-20" => " AND v.ClassificationAr IN (N'تعميم', N'قرار')",
            "RPT-21" => " AND (v.ClassificationAr LIKE N'%محضر%' OR v.ClassificationAr LIKE N'%خطة%' OR v.ClassificationAr IN (N'تقرير', N'مذكرة'))",
            _ => string.Empty
        };

        var sql = $"""
            {VisibleDeptsCte}
            SELECT
                v.Id, v.RegistryNumber, v.HijriYear, v.Direction, v.ClassificationAr,
                v.Subject, v.Status, v.Priority, v.SecrecyLevel, v.OwnerDepartmentNameAr,
                v.ExternalEntityNameAr, v.RegisteredHijriDate, v.RegisteredAtUtc,
                v.DueDateUtc, v.DueDateHijri, v.IsRoutingLocked, v.NeedsReply,
                v.IsDelivered, v.IsSettled, v.AttachmentCount, v.RecipientsCount, v.RecipientsSummaryAr
            FROM [reports].[vw_CorrespondenceRegister] v
            WHERE {rlsWhere} {extraFilter}
            ORDER BY v.RegisteredAtUtc DESC;
            """;

        var list = await _dapper.QueryAsync<RegRow>(sql, p, ct);

        if (code.Equals("RPT-10", StringComparison.OrdinalIgnoreCase) && filters.RegistryNumbers is { Count: > 0 })
        {
            var wanted = filters.RegistryNumbers
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim().ToUpperInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            list = list.Where(r => wanted.Contains(r.RegistryNumber.Trim().ToUpperInvariant())).ToList();
        }

        if (code.Equals("RPT-06", StringComparison.OrdinalIgnoreCase) || code.Equals("RPT-10", StringComparison.OrdinalIgnoreCase))
        {
            var headers = new[] { "رقم القيد", "النوع", "الموضوع", "الإدارة / الجهات المستلمة", "التاريخ الهجري", "توقيع المستلم" };
            var rows = list.Select(r => (IReadOnlyList<string>)
            [
                r.RegistryNumber,
                MapDirection(r.Direction),
                r.Subject,
                !string.IsNullOrWhiteSpace(r.RecipientsSummaryAr) ? r.RecipientsSummaryAr : (r.ExternalEntityNameAr ?? r.OwnerDepartmentNameAr),
                r.RegisteredHijriDate,
                "________________"
            ]).ToList();
            return new(code, titleAr, groupNameAr, $"إجمالي الكشف: {rows.Count}", headers, rows, new Dictionary<string, string> { ["العدد"] = rows.Count.ToString() });
        }

        var fullHeaders = new[] { "رقم القيد", "التصنيف", "الموضوع", "الوحدة المالكة", "الجهة / الجهات الخارجية", "التاريخ الهجري", "الأولوية", "الحالة", "المرفقات" };
        var fullRows = list.Select(r => (IReadOnlyList<string>)
        [
            r.RegistryNumber,
            $"{MapDirection(r.Direction)} / {r.ClassificationAr}",
            r.Subject,
            r.OwnerDepartmentNameAr,
            !string.IsNullOrWhiteSpace(r.RecipientsSummaryAr) ? r.RecipientsSummaryAr : (r.ExternalEntityNameAr ?? "-"),
            r.RegisteredHijriDate,
            MapPriority(r.Priority),
            MapStatus(r.Status),
            r.AttachmentCount.ToString()
        ]).ToList();

        var metrics = new Dictionary<string, string>
        {
            ["إجمالي السجلات"] = fullRows.Count.ToString(),
            ["المسددة"] = list.Count(x => x.IsSettled).ToString(),
            ["واجبة الرد المفتوحة"] = list.Count(x => x.NeedsReply && !x.IsSettled).ToString()
        };

        return new(code, titleAr, groupNameAr, "تقرير مستخرج آلياً وفق صلاحيات الوصول المطبقة", fullHeaders, fullRows, metrics);
    }

    private sealed record ArchiveRow(string BoxNumber, string BoxTitleAr, string ShelfLocation, string FileCode, string RegistryNumber, string Subject, short RetentionExpiryHijriYear, string BoxStatusAr, string? ArchiveFolderNameAr = null);

    private async Task<ReportTabularDataset> FetchArchiveReportAsync(string code, string titleAr, string groupNameAr, ReportFilterRequest filters, object p, CancellationToken ct)
    {
        short activeYear = 1448;
        if (_hijriClock is not null)
        {
            var ctx = await _hijriClock.GetCalendarContextAsync(ct);
            activeYear = ctx.ActiveHijriYear;
        }

        var expiryCutoff = (short)((filters.HijriYear ?? activeYear) + 2);
        var filterExpiring = code == "RPT-27"
            ? $" AND ar.IsDisposed = 0 AND ar.RetentionExpiryHijriYear <= {expiryCutoff}"
            : string.Empty;

        var sql = $"""
            {VisibleDeptsCte}
            SELECT
                b.BoxNumber, b.TitleAr AS BoxTitleAr, b.ShelfLocation, ar.FileCode,
                c.RegistryNumber, c.Subject, ar.RetentionExpiryHijriYear, b.StatusAr AS BoxStatusAr,
                af.NameAr AS ArchiveFolderNameAr
            FROM [dms].[ArchiveBoxes] b
            LEFT JOIN [dms].[CorrespondenceArchiveRecords] ar ON ar.ArchiveBoxId = b.Id AND ar.IsDeleted = 0
            LEFT JOIN [dms].[ArchiveFolders] af ON ar.ArchiveFolderId = af.Id AND af.IsDeleted = 0
            LEFT JOIN [core].[Correspondences] c ON ar.CorrespondenceId = c.Id AND c.IsDeleted = 0
            WHERE b.IsDeleted = 0
              AND (@BoxId IS NULL OR b.Id = @BoxId)
              AND (
                c.Id IS NULL OR (
                    c.SecrecyLevel <= @Clearance
                    AND (
                        (
                            EXISTS (
                                SELECT 1 FROM [iam].[UserYearAccess] y
                                WHERE y.UserId = @UserId AND y.HijriYear = c.HijriYear AND y.CanRead = 1
                            )
                            AND (
                                @ScopeLevel = 4
                                OR (@ScopeLevel = 3 AND (c.OwnerDepartmentId IN (SELECT Id FROM VisibleDepts) OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                                OR (@ScopeLevel = 2 AND (c.OwnerDepartmentId = @UserDeptId OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                                OR (@ScopeLevel = 1 AND ((c.OwnerDepartmentId = @UserDeptId AND c.OwnerSectionId = @UserSecId) OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                            )
                        )
                        OR EXISTS (
                            SELECT 1 FROM ActiveDelegations ad
                            INNER JOIN [iam].[UserYearAccess] dy ON dy.UserId = ad.DelegatorUserId AND dy.HijriYear = c.HijriYear AND dy.CanRead = 1
                            WHERE c.OwnerDepartmentId = ad.DepartmentId
                        )
                    )
                )
              )
              {filterExpiring}
            ORDER BY b.BoxNumber, ar.FileCode;
            """;

        var list = await _dapper.QueryAsync<ArchiveRow>(sql, p, ct);
        var headers = new[] { "رقم الصندوق", "عنوان الصندوق", "موقع الرف", "رمز الملف", "رقم القيد", "الموضوع", "سنة انتهاء الحفظ", "الحالة" };
        var rows = list.Select(r => (IReadOnlyList<string>)
        [
            r.BoxNumber, r.BoxTitleAr, r.ShelfLocation, r.FileCode ?? "-",
            r.RegistryNumber ?? "-", r.Subject ?? "(صندوق فارغ)",
            r.RetentionExpiryHijriYear > 0 ? $"{r.RetentionExpiryHijriYear} هـ" : "-",
            r.BoxStatusAr
        ]).ToList();

        return new(code, titleAr, groupNameAr, $"إجمالي القيود الأرشيفية: {rows.Count}", headers, rows, new Dictionary<string, string> { ["عدد السجلات"] = rows.Count.ToString() });
    }

    private sealed record RoutingRow(string RegistryNumber, string Subject, int SequenceOrder, string FromDepartmentNameAr, string ToDepartmentNameAr, bool IsPrimary, byte RoutingStatus, string SentHijriDate, byte EscalationLevel);

    private async Task<ReportTabularDataset> FetchRoutingTrailReportAsync(string code, string titleAr, string groupNameAr, object p, CancellationToken ct)
    {
        var extra = code == "RPT-16" ? " AND (r.EscalationLevel > 0 OR (r.StepDueDateUtc < SYSUTCDATETIME() AND r.RoutingStatus <> 4))" : string.Empty;
        var sql = $"""
            {VisibleDeptsCte}
            SELECT
                r.RegistryNumber, r.Subject, r.SequenceOrder, r.FromDepartmentNameAr, r.ToDepartmentNameAr,
                r.IsPrimary, r.RoutingStatus, r.SentHijriDate, r.EscalationLevel
            FROM [reports].[vw_RoutingAuditTrail] r
            INNER JOIN [core].[Correspondences] c ON r.CorrespondenceId = c.Id AND c.IsDeleted = 0
            WHERE r.SecrecyLevel <= @Clearance
              AND (@HijriYear IS NULL OR r.HijriYear = @HijriYear)
              AND (@DepartmentId IS NULL OR r.ToDepartmentId = @DepartmentId OR c.OwnerDepartmentId = @DepartmentId)
              AND (@FromUtc IS NULL OR r.SentAtUtc >= @FromUtc)
              AND (@ToUtc IS NULL OR r.SentAtUtc <= @ToUtc)
              AND (
                  (
                      EXISTS (
                          SELECT 1 FROM [iam].[UserYearAccess] y
                          WHERE y.UserId = @UserId AND y.HijriYear = r.HijriYear AND y.CanRead = 1
                      )
                      AND (
                          @ScopeLevel = 4
                          OR (@ScopeLevel = 3 AND (c.OwnerDepartmentId IN (SELECT Id FROM VisibleDepts) OR r.ToDepartmentId IN (SELECT Id FROM VisibleDepts) OR r.ToEmployeeId = @EmpId OR r.FromUserId = @UserId))
                          OR (@ScopeLevel = 2 AND (c.OwnerDepartmentId = @UserDeptId OR r.ToDepartmentId = @UserDeptId OR r.ToEmployeeId = @EmpId OR r.FromUserId = @UserId))
                          OR (@ScopeLevel = 1 AND ((c.OwnerDepartmentId = @UserDeptId AND c.OwnerSectionId = @UserSecId) OR r.ToSectionId = @UserSecId OR r.ToEmployeeId = @EmpId OR r.FromUserId = @UserId))
                      )
                  )
                  OR EXISTS (
                      SELECT 1 FROM ActiveDelegations ad
                      INNER JOIN [iam].[UserYearAccess] dy ON dy.UserId = ad.DelegatorUserId AND dy.HijriYear = r.HijriYear AND dy.CanRead = 1
                      WHERE c.OwnerDepartmentId = ad.DepartmentId OR r.ToDepartmentId = ad.DepartmentId
                  )
              )
              {extra}
            ORDER BY r.SentAtUtc DESC;
            """;

        var list = await _dapper.QueryAsync<RoutingRow>(sql, p, ct);
        var headers = new[] { "رقم القيد", "الموضوع", "م", "من وحدة", "إلى وحدة", "الصفة", "تاريخ الإحالة", "الحالة", "مستوى التصعيد" };
        var rows = list.Select(r => (IReadOnlyList<string>)
        [
            r.RegistryNumber, r.Subject, r.SequenceOrder.ToString(),
            r.FromDepartmentNameAr, r.ToDepartmentNameAr,
            r.IsPrimary ? "أساسية" : "نسخة للعلم",
            r.SentHijriDate, r.RoutingStatus.ToString(), r.EscalationLevel.ToString()
        ]).ToList();

        return new(code, titleAr, groupNameAr, $"سجلات حركة الإحالات: {rows.Count}", headers, rows, new Dictionary<string, string> { ["عدد الإحالات"] = rows.Count.ToString() });
    }

    private sealed record PerfSampleRow(string DepartmentNameAr, DateTime RegisteredAtUtc, DateTime? DueDateUtc, bool IsSettled, DateTime? SettledAtUtc);

    private async Task<ReportTabularDataset> FetchPerformanceReportAsync(string code, string titleAr, string groupNameAr, object p, CancellationToken ct)
    {
        IReadOnlySet<DateOnly>? holidays = null;
        DateTimeOffset nowOffset = DateTimeOffset.UtcNow;
        if (_hijriClock is not null)
        {
            var ctx = await _hijriClock.GetCalendarContextAsync(ct);
            holidays = ctx.Holidays;
            nowOffset = ctx.ServerUtcNow;
        }

        var sql = $"""
            {VisibleDeptsCte}
            SELECT d.NameAr AS DepartmentNameAr,
                   c.RegisteredAtUtc,
                   c.DueDateUtc,
                   c.IsSettled,
                   c.SettledAtUtc
            FROM [core].[Correspondences] c
            INNER JOIN [iam].[Departments] d ON c.OwnerDepartmentId = d.Id
            WHERE c.IsDeleted = 0
              AND c.SecrecyLevel <= @Clearance
              AND (@HijriYear IS NULL OR c.HijriYear = @HijriYear)
              AND (@DepartmentId IS NULL OR c.OwnerDepartmentId = @DepartmentId)
              AND (@FromUtc IS NULL OR c.RegisteredAtUtc >= @FromUtc)
              AND (@ToUtc IS NULL OR c.RegisteredAtUtc <= @ToUtc)
              AND (
                  (
                      EXISTS (
                          SELECT 1 FROM [iam].[UserYearAccess] y
                          WHERE y.UserId = @UserId AND y.HijriYear = c.HijriYear AND y.CanRead = 1
                      )
                      AND (
                          @ScopeLevel = 4
                          OR (@ScopeLevel = 3 AND (c.OwnerDepartmentId IN (SELECT Id FROM VisibleDepts) OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                          OR (@ScopeLevel = 2 AND (c.OwnerDepartmentId = @UserDeptId OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                          OR (@ScopeLevel = 1 AND ((c.OwnerDepartmentId = @UserDeptId AND c.OwnerSectionId = @UserSecId) OR c.AssignedEmployeeId = @EmpId OR c.RegisteredByUserId = @UserId))
                      )
                  )
                  OR EXISTS (
                      SELECT 1 FROM ActiveDelegations ad
                      INNER JOIN [iam].[UserYearAccess] dy ON dy.UserId = ad.DelegatorUserId AND dy.HijriYear = c.HijriYear AND dy.CanRead = 1
                      WHERE c.OwnerDepartmentId = ad.DepartmentId
                  )
              );
            """;

        var samples = await _dapper.QueryAsync<PerfSampleRow>(sql, p, ct);
        var headers = new[] { "الإدارة العامة", "إجمالي المعاملات", "المسددة", "المتأخرة عن SLA", "متوسط أيام العمل (السبت-الأربعاء)", "نسبة الإنجاز %" };
        var rows = samples
            .GroupBy(s => s.DepartmentNameAr)
            .Select(g =>
            {
                var total = g.Count();
                var settled = g.Count(x => x.IsSettled);
                var overdue = 0;
                var totalWorkdays = 0;
                foreach (var item in g)
                {
                    var eval = WorkdayCalculator.EvaluateSla(
                        nowOffset,
                        new DateTimeOffset(item.RegisteredAtUtc, TimeSpan.Zero),
                        item.DueDateUtc.HasValue ? new DateTimeOffset(item.DueDateUtc.Value, TimeSpan.Zero) : null,
                        75,
                        item.IsSettled,
                        item.SettledAtUtc.HasValue ? new DateTimeOffset(item.SettledAtUtc.Value, TimeSpan.Zero) : null,
                        holidays);
                    if (eval.State is SlaHealthState.Overdue or SlaHealthState.CompletedLate)
                    {
                        overdue++;
                    }
                    totalWorkdays += eval.ElapsedWorkdays;
                }
                var avgWorkdays = total > 0 ? Math.Round((double)totalWorkdays / total, 1) : 0.0;
                var pct = total > 0 ? Math.Round((double)settled / total * 100.0, 1) : 100.0;
                return (Total: total, Row: (IReadOnlyList<string>)[g.Key, total.ToString(), settled.ToString(), overdue.ToString(), avgWorkdays.ToString("0.0"), $"{pct}%"]);
            })
            .OrderByDescending(x => x.Total)
            .Select(x => x.Row)
            .ToList();

        return new(code, titleAr, groupNameAr, "تحليل التزام الوحدات الإدارية بمؤشرات SLA وفق تقويم العمل الرسمي", headers, rows, new Dictionary<string, string> { ["عدد الإدارات"] = rows.Count.ToString() });
    }

    private async Task<ReportTabularDataset> FetchSingleOrLetterReportAsync(
        string code, string titleAr, string groupNameAr, ReportFilterRequest filters, object p, string rlsWhere, CancellationToken ct)
    {
        LetterTemplateRow? tpl = null;
        if (filters.LetterTemplateId.HasValue)
        {
            const string tplSql = """
                SELECT TOP 1 NameAr, BodyTemplate, FooterText, DefaultHeaderLinesJson, DefaultFooterText, ShowBarcodeByDefault, RequiresOfficialSeal
                FROM [config].[LetterTemplates]
                WHERE Id = @LetterTemplateId AND IsDeleted = 0;
                """;
            tpl = await _dapper.QuerySingleOrDefaultAsync<LetterTemplateRow>(tplSql, new { filters.LetterTemplateId }, ct);
        }

        // Standalone Official Letter Draft (RPT-24 without linked CorrespondenceId):
        // Never fall back to grabbing a random latest correspondence from DB.
        if (code == "RPT-24" && !filters.CorrespondenceId.HasValue)
        {
            var hijriNow = "1448-01-01";
            var utcNow = DateTimeOffset.UtcNow;
            if (_hijriClock is not null)
            {
                var ctx = await _hijriClock.GetCalendarContextAsync(ct);
                hijriNow = ctx.TodayHijriIso;
                utcNow = ctx.ServerUtcNow;
            }

            var recipient = string.IsNullOrWhiteSpace(filters.RecipientTitleAr)
                ? "الأخ/ المحترم"
                : filters.RecipientTitleAr.Trim();
            var subject = string.IsNullOrWhiteSpace(filters.LetterSubjectAr)
                ? (tpl?.NameAr ?? "خطاب رسمي صادر")
                : filters.LetterSubjectAr.Trim();
            var regRef = "مسودة خطاب رسمي";
            var gregorian = utcNow.ToString("yyyy-MM-dd");
            var body = string.IsNullOrWhiteSpace(filters.LetterBody)
                ? InterpolateLetterPlaceholders(tpl?.BodyTemplate ?? string.Empty, regRef, recipient, hijriNow, gregorian, subject, "الإدارة المختصة")
                : filters.LetterBody;
            var footerSign = string.IsNullOrWhiteSpace(filters.SignatureFooterAr)
                ? (tpl?.DefaultFooterText ?? tpl?.FooterText ?? string.Empty)
                : filters.SignatureFooterAr.Trim();

            var letter = new OfficialLetterDetail(
                IsStandaloneDraft: true,
                RegistryNumber: regRef,
                HijriDateText: hijriNow,
                GregorianDateText: gregorian,
                RecipientTitleAr: recipient,
                LetterSubjectAr: subject,
                LetterBody: body,
                SignatureFooterAr: footerSign,
                CustomRightHeader: filters.CustomRightHeader,
                CustomLeftHeader: filters.CustomLeftHeader,
                CustomFooterText: filters.CustomFooterText,
                ShowQrAndBarcode: filters.ShowQrAndBarcode ?? (tpl?.ShowBarcodeByDefault ?? false),
                RequiresOfficialSeal: tpl?.RequiresOfficialSeal ?? false,
                DepartmentNameAr: null,
                SignedQrPayload: null,
                AttachmentCount: 0);

            var draftRows = new List<IReadOnlyList<string>>
            {
                new[] { "المرجع", regRef },
                new[] { "المخاطب", recipient },
                new[] { "الموضوع", subject },
                new[] { "التاريخ الهجري", hijriNow },
                new[] { "النص", body }
            };

            return new(
                code,
                titleAr,
                groupNameAr,
                $"مسودة خطاب رسمي — {subject}",
                ["البند", "القيمة"],
                draftRows,
                new Dictionary<string, string> { ["النوع"] = "مسودة خطاب مستقل" },
                CoverDetail: null,
                LetterDetail: letter);
        }

        var sql = $"""
            {VisibleDeptsCte}
            SELECT TOP 1
                v.Id, v.RegistryNumber, v.HijriYear, v.Direction, v.ClassificationAr,
                v.Subject, c.SummaryAr, v.OwnerDepartmentNameAr, v.ExternalEntityNameAr,
                v.RegisteredHijriDate, v.RegisteredAtUtc, v.DueDateHijri, v.Priority,
                v.SecrecyLevel, v.Status, ISNULL(c.SignedQrPayload, N'') AS SignedQrPayload, v.AttachmentCount
            FROM [reports].[vw_CorrespondenceRegister] v
            INNER JOIN [core].[Correspondences] c ON v.Id = c.Id
            WHERE {rlsWhere}
              AND (@CorrespondenceId IS NULL OR v.Id = @CorrespondenceId)
            ORDER BY v.RegisteredAtUtc DESC;
            """;

        var detailRow = await _dapper.QuerySingleOrDefaultAsync<CoverQueryRow>(sql, p, ct);
        if (detailRow is null)
        {
            return new(code, titleAr, groupNameAr, "لا توجد معاملة مطابقة لمعايير العرض والصلاحية", ["البيان", "القيمة"], [["الحالة", "لم يُعثر على سجل مطابق"]], new Dictionary<string, string>());
        }

        var resolvedBody = filters.LetterBody
            ?? (tpl is not null
                ? InterpolateLetterPlaceholders(
                    tpl.BodyTemplate,
                    detailRow.RegistryNumber,
                    filters.RecipientTitleAr ?? detailRow.ExternalEntityNameAr ?? "المختصين المحترمين",
                    detailRow.RegisteredHijriDate,
                    detailRow.RegisteredAtUtc.ToString("yyyy-MM-dd"),
                    detailRow.Subject,
                    detailRow.OwnerDepartmentNameAr)
                : detailRow.SummaryAr)
            ?? string.Empty;

        var cover = new CorrespondenceCoverDetail(
            detailRow.Id, detailRow.RegistryNumber, detailRow.HijriYear,
            MapDirection(detailRow.Direction), detailRow.ClassificationAr,
            detailRow.Subject, resolvedBody,
            detailRow.OwnerDepartmentNameAr, detailRow.ExternalEntityNameAr,
            detailRow.RegisteredHijriDate, detailRow.RegisteredAtUtc,
            detailRow.DueDateHijri, MapPriority(detailRow.Priority),
            MapSecrecy(detailRow.SecrecyLevel), MapStatus(detailRow.Status),
            detailRow.SignedQrPayload, detailRow.AttachmentCount);

        OfficialLetterDetail? letterDetail = null;
        if (code == "RPT-24")
        {
            var recipient = string.IsNullOrWhiteSpace(filters.RecipientTitleAr)
                ? (detailRow.ExternalEntityNameAr ?? "المخاطب الكريم")
                : filters.RecipientTitleAr.Trim();
            var subject = string.IsNullOrWhiteSpace(filters.LetterSubjectAr)
                ? detailRow.Subject
                : filters.LetterSubjectAr.Trim();
            var footerSign = string.IsNullOrWhiteSpace(filters.SignatureFooterAr)
                ? (tpl?.DefaultFooterText ?? tpl?.FooterText ?? string.Empty)
                : filters.SignatureFooterAr.Trim();

            letterDetail = new OfficialLetterDetail(
                IsStandaloneDraft: false,
                RegistryNumber: detailRow.RegistryNumber,
                HijriDateText: detailRow.RegisteredHijriDate,
                GregorianDateText: detailRow.RegisteredAtUtc.ToString("yyyy-MM-dd"),
                RecipientTitleAr: recipient,
                LetterSubjectAr: subject,
                LetterBody: resolvedBody,
                SignatureFooterAr: footerSign,
                CustomRightHeader: filters.CustomRightHeader,
                CustomLeftHeader: filters.CustomLeftHeader,
                CustomFooterText: filters.CustomFooterText,
                ShowQrAndBarcode: filters.ShowQrAndBarcode ?? (tpl?.ShowBarcodeByDefault ?? true),
                RequiresOfficialSeal: tpl?.RequiresOfficialSeal ?? false,
                DepartmentNameAr: detailRow.OwnerDepartmentNameAr,
                SignedQrPayload: detailRow.SignedQrPayload,
                AttachmentCount: detailRow.AttachmentCount);
        }

        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "رقم القيد", cover.RegistryNumber },
            new[] { "الموضوع", letterDetail?.LetterSubjectAr ?? cover.Subject },
            new[] { "الإدارة المالكة", cover.DepartmentNameAr },
            new[] { "الجهة", letterDetail?.RecipientTitleAr ?? cover.ExternalEntityNameAr ?? "-" },
            new[] { "التاريخ الهجري", cover.RegisteredHijriDate },
            new[] { "الأولوية / السرية", $"{cover.PriorityAr} / {cover.SecrecyAr}" }
        };

        return new(code, titleAr, groupNameAr, $"معاملة رقم {cover.RegistryNumber}", ["البند", "القيمة"], rows, new Dictionary<string, string> { ["رقم القيد"] = cover.RegistryNumber }, cover, letterDetail);
    }

    private static string InterpolateLetterPlaceholders(
        string template,
        string registryNumber,
        string recipientTitle,
        string hijriDate,
        string gregorianDate,
        string subject,
        string departmentName) =>
        template
            .Replace("{{RegistryNumber}}", registryNumber, StringComparison.OrdinalIgnoreCase)
            .Replace("{{RecipientTitle}}", recipientTitle, StringComparison.OrdinalIgnoreCase)
            .Replace("{{HijriDate}}", hijriDate, StringComparison.OrdinalIgnoreCase)
            .Replace("{{GregorianDate}}", gregorianDate, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Subject}}", subject, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Department}}", departmentName, StringComparison.OrdinalIgnoreCase);

    private sealed record LetterTemplateRow(
        string NameAr,
        string BodyTemplate,
        string? FooterText,
        string? DefaultHeaderLinesJson,
        string? DefaultFooterText,
        bool ShowBarcodeByDefault,
        bool RequiresOfficialSeal);

    private sealed record CoverQueryRow(
        Guid Id, string RegistryNumber, short HijriYear, byte Direction, string ClassificationAr,
        string Subject, string? SummaryAr, string OwnerDepartmentNameAr, string? ExternalEntityNameAr,
        string RegisteredHijriDate, DateTime RegisteredAtUtc, string? DueDateHijri,
        byte Priority, byte SecrecyLevel, byte Status, string SignedQrPayload, int AttachmentCount);

    private sealed record AuditQueryRow(DateTime OccurredAtUtc, string Username, string ActionType, string EntityName, string EntityId, string SummaryAr);

    private async Task<ReportTabularDataset> FetchGovernanceOrAuditReportAsync(string code, string titleAr, string groupNameAr, object p, CancellationToken ct)
    {
        var sql = code == "RPT-28"
            ? """
              SELECT OccurredAtUtc, Username, ActionType, EntityName, EntityId, SummaryAr
              FROM (
                  SELECT OccurredAtUtc, ISNULL(UsernameAttempted, N'-') AS Username,
                         CASE WHEN Succeeded = 1 THEN N'دخول ناجح' ELSE N'محاولة فاشلة' END AS ActionType,
                         N'audit.LoginLogs (' + ClientApp + N')' AS EntityName, IpAddress AS EntityId, ISNULL(FailureReason, N'سليم') AS SummaryAr
                  FROM [audit].[LoginLogs]
                  WHERE (@FromUtc IS NULL OR OccurredAtUtc >= @FromUtc) AND (@ToUtc IS NULL OR OccurredAtUtc <= @ToUtc)
                  UNION ALL
                  SELECT OccurredAtUtc, ISNULL(Username, N'system') AS Username,
                         ActionType, N'audit.AuditLogs (' + EntityName + N')' AS EntityName, ISNULL(EntityId, N'-') AS EntityId, ISNULL(SummaryAr, N'-') AS SummaryAr
                  FROM [audit].[AuditLogs]
                  WHERE (@FromUtc IS NULL OR OccurredAtUtc >= @FromUtc) AND (@ToUtc IS NULL OR OccurredAtUtc <= @ToUtc)
                  UNION ALL
                  SELECT PrintedAtUtc AS OccurredAtUtc, Username,
                         N'طباعة وتصدير (' + OutputFormat + N')' AS ActionType,
                         N'reports.DocumentPrintLogs (' + ReportCode + N')' AS EntityName,
                         ISNULL(CAST(CorrespondenceId AS NVARCHAR(40)), N'-') AS EntityId,
                         WatermarkText AS SummaryAr
                  FROM [reports].[DocumentPrintLogs]
                  WHERE (@FromUtc IS NULL OR PrintedAtUtc >= @FromUtc) AND (@ToUtc IS NULL OR PrintedAtUtc <= @ToUtc)
                  UNION ALL
                  SELECT StartedAtUtc AS OccurredAtUtc, N'ops-backup' AS Username,
                         N'نسخ احتياطي (' + BackupType + N')' AS ActionType,
                         N'ops.BackupJobLogs' AS EntityName,
                         CAST(Id AS NVARCHAR(40)) AS EntityId,
                         Status + CASE WHEN VerifyOnlySucceeded = 1 THEN N' — RESTORE VERIFYONLY OK' ELSE N'' END AS SummaryAr
                  FROM [ops].[BackupJobLogs]
                  WHERE (@FromUtc IS NULL OR StartedAtUtc >= @FromUtc) AND (@ToUtc IS NULL OR StartedAtUtc <= @ToUtc)
                  UNION ALL
                  SELECT StartedAtUtc AS OccurredAtUtc, N'ops-scheduler' AS Username,
                         N'مهمة مجدولة (' + JobName + N')' AS ActionType,
                         N'ops.ScheduledJobRuns' AS EntityName,
                         CAST(Id AS NVARCHAR(40)) AS EntityId,
                         Status + ISNULL(N' — ' + SummaryMessage, N'') AS SummaryAr
                  FROM [ops].[ScheduledJobRuns]
                  WHERE (@FromUtc IS NULL OR StartedAtUtc >= @FromUtc) AND (@ToUtc IS NULL OR StartedAtUtc <= @ToUtc)
              ) g
              ORDER BY g.OccurredAtUtc DESC;
              """
            : """
              SELECT OccurredAtUtc, ISNULL(Username, N'system') AS Username,
                     ActionType, EntityName, ISNULL(EntityId, N'-') AS EntityId, ISNULL(SummaryAr, N'-') AS SummaryAr
              FROM [audit].[AuditLogs]
              WHERE EntityName IN (N'Correspondence', N'CorrespondenceRouting', N'CorrespondenceArchiveRecord')
                AND (@FromUtc IS NULL OR OccurredAtUtc >= @FromUtc)
                AND (@ToUtc IS NULL OR OccurredAtUtc <= @ToUtc)
              ORDER BY OccurredAtUtc DESC;
              """;

        var list = await _dapper.QueryAsync<AuditQueryRow>(sql, p, ct);
        var headers = new[] { "الوقت المركزي UTC", "المستخدم", "الإجراء", "الكيان / التطبيق", "المعرّف / IP", "البيان" };
        var rows = list.Select(a => (IReadOnlyList<string>)
        [
            a.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm:ss"),
            a.Username,
            a.ActionType,
            a.EntityName,
            a.EntityId,
            a.SummaryAr
        ]).ToList();

        return new(code, titleAr, groupNameAr, $"إجمالي القيود الرقابية: {rows.Count}", headers, rows, new Dictionary<string, string> { ["إجمالي الأحداث"] = rows.Count.ToString() });
    }

    private static string MapDirection(byte d) => (CorrespondenceDirection)d switch
    {
        CorrespondenceDirection.Inbound => "وارد",
        CorrespondenceDirection.Outbound => "صادر",
        _ => "داخلي"
    };

    private static string MapPriority(byte p) => (PriorityLevel)p switch
    {
        PriorityLevel.Important => "مهم",
        PriorityLevel.Urgent => "عاجل",
        PriorityLevel.VeryUrgent => "عاجل جداً",
        _ => "عادي"
    };

    private static string MapSecrecy(byte s) => (SecrecyLevel)s switch
    {
        SecrecyLevel.Restricted => "خاص",
        SecrecyLevel.Secret => "سري",
        SecrecyLevel.TopSecret => "سري للغاية",
        _ => "عام"
    };

    private static string MapStatus(byte st) => (CorrespondenceStatus)st switch
    {
        CorrespondenceStatus.Registered => "مسجلة",
        CorrespondenceStatus.UnderStudy => "قيد الدراسة",
        CorrespondenceStatus.Routed => "محالة",
        CorrespondenceStatus.Replied => "تم الرد",
        CorrespondenceStatus.Delivered => "مسلّمة",
        CorrespondenceStatus.Settled => "مسددة",
        CorrespondenceStatus.Archived => "مؤرشفة",
        CorrespondenceStatus.Closed => "مغلقة",
        _ => "غير محدد"
    };
}
