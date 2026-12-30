using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/import")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminImportController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminImportController(
        TarasolDbContext db,
        IPasswordHasher passwordHasher,
        IServerClock clock,
        ICurrentUserService currentUser)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record ImportValidationError(int RowNumber, string ColumnName, string Message);

    public sealed record BulkImportResultDto(
        bool DryRun,
        bool Committed,
        int TotalRows,
        int ValidRows,
        IReadOnlyList<ImportValidationError> Errors,
        int CreatedDepartments,
        int CreatedSections,
        int CreatedEmployees,
        int CreatedUsers,
        int CreatedEntities);

    [HttpGet("templates/organization.xlsx")]
    public IActionResult DownloadOrganizationTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("الهيكل والموظفين");
        ws.RightToLeft = true;

        var headers = new[]
        {
            "رمز الإدارة", "اسم الإدارة", "رمز الإدارة الأب", "رمز القسم", "اسم القسم",
            "الرقم الوظيفي", "اسم الموظف", "المسمى الوظيفي", "اسم المستخدم", "كلمة المرور", "رمز الدور"
        };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#114B43");
            cell.Style.Font.FontColor = XLColor.White;
        }

        ws.Cell(2, 1).Value = "DEP-ADM";
        ws.Cell(2, 2).Value = "الإدارة العامة للشؤون الإدارية";
        ws.Cell(2, 3).Value = "";
        ws.Cell(2, 4).Value = "SEC-ADM-01";
        ws.Cell(2, 5).Value = "شؤون الديوان";
        ws.Cell(2, 6).Value = "EMP-1001";
        ws.Cell(2, 7).Value = "محمد عبدالله السالم";
        ws.Cell(2, 8).Value = "أخصائي قيد";
        ws.Cell(2, 9).Value = "clerk.salem";
        ws.Cell(2, 10).Value = "";
        ws.Cell(2, 10).CreateComment().AddText("أدخل كلمة مرور مبدئية لا تقل عن 6 خانات (حروف أو أرقام أو خليط).");
        ws.Cell(2, 11).Value = "RegistryClerk";
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "tarasol-organization-template.xlsx");
    }

    [HttpGet("templates/external-entities.xlsx")]
    public IActionResult DownloadExternalEntitiesTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("الجهات الخارجية");
        ws.RightToLeft = true;

        var headers = new[] { "الرمز", "اسم الجهة", "التصنيف", "المحافظة", "الهاتف", "البريد الإلكتروني", "العنوان" };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#114B43");
            cell.Style.Font.FontColor = XLColor.White;
        }

        ws.Cell(2, 1).Value = "EXT-MOF";
        ws.Cell(2, 2).Value = "الجهة الخارجية (أ)";
        ws.Cell(2, 3).Value = "مؤسسة";
        ws.Cell(2, 4).Value = "المنطقة الوسطى";
        ws.Cell(2, 5).Value = "01-000100";
        ws.Cell(2, 6).Value = "office@example.local";
        ws.Cell(2, 7).Value = "المنطقة الوسطى";
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "tarasol-external-entities-template.xlsx");
    }

    [HttpGet("export/organization.xlsx")]
    public async Task<IActionResult> ExportCurrentOrganization(CancellationToken cancellationToken)
    {
        var depts = await _db.Departments.AsNoTracking().OrderBy(d => d.DisplayOrder).ThenBy(d => d.Code).ToListAsync(cancellationToken);
        var deptById = depts.ToDictionary(d => d.Id);
        var sections = await _db.Sections.AsNoTracking().OrderBy(s => s.DisplayOrder).ThenBy(s => s.Code).ToListAsync(cancellationToken);
        var secById = sections.ToDictionary(s => s.Id);
        var employees = await _db.Employees.AsNoTracking().OrderBy(e => e.EmployeeNumber).ToListAsync(cancellationToken);
        var usersByEmp = await _db.Users.AsNoTracking()
            .Include(u => u.RoleTemplate)
            .ToDictionaryAsync(u => u.EmployeeId, cancellationToken);

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("الهيكل والموظفين الحالي");
        ws.RightToLeft = true;

        var headers = new[]
        {
            "رمز الإدارة", "اسم الإدارة", "رمز الإدارة الأب", "رمز القسم", "اسم القسم",
            "الرقم الوظيفي", "اسم الموظف", "المسمى الوظيفي", "اسم المستخدم", "كلمة المرور", "رمز الدور", "الحالة"
        };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#114B43");
            cell.Style.Font.FontColor = XLColor.White;
        }

        var row = 2;
        var coveredDeptIds = new HashSet<Guid>();
        var coveredSecIds = new HashSet<Guid>();

        foreach (var emp in employees)
        {
            var dept = deptById.GetValueOrDefault(emp.DepartmentId);
            var parent = dept?.ParentDepartmentId is { } pid ? deptById.GetValueOrDefault(pid) : null;
            var sec = emp.SectionId is { } sid ? secById.GetValueOrDefault(sid) : null;
            var usr = usersByEmp.GetValueOrDefault(emp.Id);
            if (dept is not null) coveredDeptIds.Add(dept.Id);
            if (sec is not null) coveredSecIds.Add(sec.Id);

            ws.Cell(row, 1).Value = dept?.Code ?? "";
            ws.Cell(row, 2).Value = dept?.NameAr ?? "";
            ws.Cell(row, 3).Value = parent?.Code ?? "";
            ws.Cell(row, 4).Value = sec?.Code ?? "";
            ws.Cell(row, 5).Value = sec?.NameAr ?? "";
            ws.Cell(row, 6).Value = emp.EmployeeNumber;
            ws.Cell(row, 7).Value = emp.FullNameAr;
            ws.Cell(row, 8).Value = emp.JobTitleAr;
            ws.Cell(row, 9).Value = usr?.Username ?? "";
            ws.Cell(row, 10).Value = "";
            ws.Cell(row, 11).Value = usr?.RoleTemplate?.Code ?? "";
            ws.Cell(row, 12).Value = emp.IsActive ? "نشط" : "مؤرشف";
            row++;
        }

        foreach (var sec in sections.Where(s => !coveredSecIds.Contains(s.Id)))
        {
            var dept = deptById.GetValueOrDefault(sec.DepartmentId);
            var parent = dept?.ParentDepartmentId is { } pid ? deptById.GetValueOrDefault(pid) : null;
            if (dept is not null) coveredDeptIds.Add(dept.Id);
            ws.Cell(row, 1).Value = dept?.Code ?? "";
            ws.Cell(row, 2).Value = dept?.NameAr ?? "";
            ws.Cell(row, 3).Value = parent?.Code ?? "";
            ws.Cell(row, 4).Value = sec.Code;
            ws.Cell(row, 5).Value = sec.NameAr;
            ws.Cell(row, 12).Value = sec.IsActive ? "نشط" : "معطّل";
            row++;
        }

        foreach (var dept in depts.Where(d => !coveredDeptIds.Contains(d.Id)))
        {
            var parent = dept.ParentDepartmentId is { } pid ? deptById.GetValueOrDefault(pid) : null;
            ws.Cell(row, 1).Value = dept.Code;
            ws.Cell(row, 2).Value = dept.NameAr;
            ws.Cell(row, 3).Value = parent?.Code ?? "";
            ws.Cell(row, 12).Value = dept.IsActive ? "نشط" : "معطّل";
            row++;
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "tarasol-organization-current.xlsx");
    }

    [HttpGet("export/external-entities.xlsx")]
    public async Task<IActionResult> ExportCurrentExternalEntities(CancellationToken cancellationToken)
    {
        var entities = await _db.ExternalEntities.AsNoTracking().OrderBy(e => e.Code).ToListAsync(cancellationToken);

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("الجهات الخارجية الحالية");
        ws.RightToLeft = true;

        var headers = new[] { "الرمز", "اسم الجهة", "التصنيف", "المحافظة", "الهاتف", "البريد الإلكتروني", "العنوان", "الحالة" };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#114B43");
            cell.Style.Font.FontColor = XLColor.White;
        }

        var row = 2;
        foreach (var e in entities)
        {
            ws.Cell(row, 1).Value = e.Code;
            ws.Cell(row, 2).Value = e.NameAr;
            ws.Cell(row, 3).Value = e.EntityTypeAr;
            ws.Cell(row, 4).Value = e.GovernorateAr ?? "";
            ws.Cell(row, 5).Value = e.Phone ?? "";
            ws.Cell(row, 6).Value = e.Email ?? "";
            ws.Cell(row, 7).Value = e.AddressAr ?? "";
            ws.Cell(row, 8).Value = e.IsActive ? "نشطة" : "معطلة";
            row++;
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "tarasol-external-entities-current.xlsx");
    }

    [HttpPost("organization")]
    [RequestSizeLimit(10_485_760)]
    public async Task<ActionResult<BulkImportResultDto>> ImportOrganization(
        IFormFile file,
        [FromQuery] bool dryRun = true,
        CancellationToken cancellationToken = default)
    {
        var rows = await ParseTabularRowsAsync(file, 11, cancellationToken);
        var errors = new List<ImportValidationError>();

        var existingDeptCodes = (await _db.Departments.AsNoTracking().Select(d => d.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingEmpNums = (await _db.Employees.AsNoTracking().Select(e => e.EmployeeNumber).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingUsernames = (await _db.Users.AsNoTracking().Select(u => u.Username).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var roleCodes = (await _db.RoleTemplates.AsNoTracking().Select(r => r.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var fileEmpNums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileUsernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var parsed = new List<(
            int RowNumber, string DeptCode, string DeptName, string? ParentDeptCode,
            string? SecCode, string? SecName, string EmpNum, string FullName, string JobTitle,
            string? Username, string? Password, string? RoleCode)>();

        for (var i = 0; i < rows.Count; i++)
        {
            var rNum = i + 2;
            var cols = rows[i];
            var deptCode = cols[0].Trim().ToUpperInvariant();
            var deptName = cols[1].Trim();
            var parentCode = string.IsNullOrWhiteSpace(cols[2]) ? null : cols[2].Trim().ToUpperInvariant();
            var secCode = string.IsNullOrWhiteSpace(cols[3]) ? null : cols[3].Trim().ToUpperInvariant();
            var secName = string.IsNullOrWhiteSpace(cols[4]) ? null : cols[4].Trim();
            var empNum = cols[5].Trim().ToUpperInvariant();
            var fullName = cols[6].Trim();
            var jobTitle = string.IsNullOrWhiteSpace(cols[7]) ? "موظف إداري" : cols[7].Trim();
            var username = string.IsNullOrWhiteSpace(cols[8]) ? null : cols[8].Trim().ToLowerInvariant();
            var password = string.IsNullOrWhiteSpace(cols[9]) ? null : cols[9];
            var roleCode = string.IsNullOrWhiteSpace(cols[10]) ? null : cols[10].Trim();

            var rowValid = true;
            if (string.IsNullOrWhiteSpace(deptCode) || deptCode.Length > 40) { errors.Add(new(rNum, "رمز الإدارة", "رمز الإدارة مطلوب وبحد أقصى 40 حرفاً.")); rowValid = false; }
            if ((string.IsNullOrWhiteSpace(deptName) && !existingDeptCodes.Contains(deptCode)) || deptName.Length > 150) { errors.Add(new(rNum, "اسم الإدارة", "اسم الإدارة مطلوب للإدارات الجديدة وبحد أقصى 150 حرفاً.")); rowValid = false; }
            if (!string.IsNullOrWhiteSpace(secCode) && secCode.Length > 40) { errors.Add(new(rNum, "رمز القسم", "رمز القسم يتجاوز 40 حرفاً.")); rowValid = false; }
            if ((secName?.Length ?? 0) > 150) { errors.Add(new(rNum, "اسم القسم", "اسم القسم يتجاوز 150 حرفاً.")); rowValid = false; }
            if (string.IsNullOrWhiteSpace(empNum) || empNum.Length > 40) { errors.Add(new(rNum, "الرقم الوظيفي", "الرقم الوظيفي مطلوب وبحد أقصى 40 حرفاً.")); rowValid = false; }
            else if (existingEmpNums.Contains(empNum) || !fileEmpNums.Add(empNum)) { errors.Add(new(rNum, "الرقم الوظيفي", $"الرقم الوظيفي ({empNum}) مكرر.")); rowValid = false; }
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 150) { errors.Add(new(rNum, "اسم الموظف", "اسم الموظف مطلوب وبحد أقصى 150 حرفاً.")); rowValid = false; }
            if (jobTitle.Length > 120) { errors.Add(new(rNum, "المسمى الوظيفي", "المسمى الوظيفي يتجاوز 120 حرفاً.")); rowValid = false; }
            if ((username?.Length ?? 0) > 80) { errors.Add(new(rNum, "اسم المستخدم", "اسم المستخدم يتجاوز 80 حرفاً.")); rowValid = false; }

            if (!string.IsNullOrWhiteSpace(username))
            {
                if (existingUsernames.Contains(username) || !fileUsernames.Add(username))
                {
                    errors.Add(new(rNum, "اسم المستخدم", $"اسم المستخدم ({username}) مكرر.")); rowValid = false;
                }
                if (string.IsNullOrWhiteSpace(password))
                {
                    errors.Add(new(rNum, "كلمة المرور", "كلمة المرور مطلوبة عند إنشاء حساب دخول.")); rowValid = false;
                }
                else
                {
                    try { PasswordComplexityPolicy.EnsureValid(password, PasswordComplexityPolicy.DefaultMinLength); }
                    catch (Exception ex) { errors.Add(new(rNum, "كلمة المرور", ex.Message)); rowValid = false; }
                }
                if (string.IsNullOrWhiteSpace(roleCode))
                {
                    errors.Add(new(rNum, "رمز الدور", "رمز الدور مطلوب عند إنشاء حساب دخول.")); rowValid = false;
                }
                else if (!roleCodes.Contains(roleCode))
                {
                    errors.Add(new(rNum, "رمز الدور", $"رمز الدور ({roleCode}) غير معرف في النظام.")); rowValid = false;
                }
            }

            if (rowValid)
            {
                parsed.Add((rNum, deptCode, deptName, parentCode, secCode, secName, empNum, fullName, jobTitle, username, password, roleCode));
            }
        }

        if (dryRun || errors.Count > 0)
        {
            return Ok(new BulkImportResultDto(dryRun, false, rows.Count, parsed.Count, errors, 0, 0, 0, 0, 0));
        }

        int createdDepts = 0, createdSecs = 0, createdEmps = 0, createdUsers = 0;
        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;

        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            createdDepts = 0; createdSecs = 0; createdEmps = 0; createdUsers = 0;
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

            var deptByCode = await _db.Departments.ToDictionaryAsync(d => d.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
            // M7-B09: Sections.Code has a global unique index
            var secByCode = await _db.Sections.ToDictionaryAsync(s => s.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var rolesByCode = await _db.RoleTemplates.ToDictionaryAsync(r => r.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var activeYear = await _db.FiscalHijriYears.Where(y => y.IsActive && !y.IsClosed).Select(y => y.HijriYear).FirstOrDefaultAsync(cancellationToken);
            var targetYr = activeYear > 0 ? activeYear : (short)1448;

            // Pass 1: Create any missing departments (unresolved parent links updated in Pass 2)
            foreach (var row in parsed)
            {
                if (!deptByCode.ContainsKey(row.DeptCode))
                {
                    var d = new Department(row.DeptCode, row.DeptName, null, deptByCode.Count + 1, utcNow, actorId);
                    _db.Departments.Add(d);
                    deptByCode[d.Code] = d;
                    createdDepts++;
                }
            }
            await _db.SaveChangesAsync(cancellationToken);

            // Pass 2: Link ParentDepartmentId safely with full multi-node cycle detection (M7-B09)
            foreach (var row in parsed.Where(r => !string.IsNullOrWhiteSpace(r.ParentDeptCode)))
            {
                if (deptByCode.TryGetValue(row.DeptCode, out var child) &&
                    deptByCode.TryGetValue(row.ParentDeptCode!, out var parent) &&
                    child.Id != parent.Id &&
                    child.ParentDepartmentId != parent.Id)
                {
                    var parentLookup = deptByCode.Values.ToDictionary(d => d.Id, d => d.ParentDepartmentId);
                    Guid? cursor = parent.Id;
                    var hasCycle = false;
                    var guard = 0;
                    while (cursor.HasValue && guard++ < 64)
                    {
                        if (cursor.Value == child.Id) { hasCycle = true; break; }
                        parentLookup.TryGetValue(cursor.Value, out cursor);
                    }
                    if (!hasCycle)
                    {
                        child.UpdateDetails(child.NameAr, parent.Id, child.ManagerEmployeeId, child.DisplayOrder, child.IsActive, utcNow, actorId);
                    }
                }
            }
            await _db.SaveChangesAsync(cancellationToken);

            // Pass 3: Sections, Employees, and Optional Users
            foreach (var row in parsed)
            {
                var dept = deptByCode[row.DeptCode];
                Guid? secId = null;
                if (!string.IsNullOrWhiteSpace(row.SecCode))
                {
                    if (!secByCode.TryGetValue(row.SecCode, out var sec))
                    {
                        sec = new Section(dept.Id, row.SecCode, string.IsNullOrWhiteSpace(row.SecName) ? row.SecCode : row.SecName!, secByCode.Count + 1, utcNow, actorId);
                        _db.Sections.Add(sec);
                        await _db.SaveChangesAsync(cancellationToken);
                        secByCode[row.SecCode] = sec;
                        createdSecs++;
                    }
                    secId = sec.Id;
                }

                var emp = new Employee(row.EmpNum, row.FullName, row.JobTitle, dept.Id, secId, null, null, utcNow, actorId);
                _db.Employees.Add(emp);
                await _db.SaveChangesAsync(cancellationToken);
                createdEmps++;

                if (!string.IsNullOrWhiteSpace(row.Username) && !string.IsNullOrWhiteSpace(row.Password))
                {
                    if (string.IsNullOrWhiteSpace(row.RoleCode) || !rolesByCode.TryGetValue(row.RoleCode, out var role))
                    {
                        throw new DomainRuleException("BR-IMPORT-ROLE-REQ", $"رمز الدور مطلوب ومطابق عند إنشاء الحساب للمستخدم ({row.Username}).");
                    }

                    var (hash, salt) = _passwordHasher.HashPassword(row.Password);
                    var traceCode = Domain.Services.ForensicTraceCodeGenerator.GenerateUnique();
                    while (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.ForensicTraceCode == traceCode, cancellationToken))
                    {
                        traceCode = Domain.Services.ForensicTraceCodeGenerator.GenerateUnique();
                    }
                    var user = new User(
                        emp.Id, row.Username, hash, salt, role.Id,
                        role.DefaultRlsScopeLevel, role.DefaultMaxClearance,
                        role.IsAdminAppRole, mustChangePassword: true, excludeFromInboxes: false, utcNow, actorId, traceCode);
                    _db.Users.Add(user);
                    await _db.SaveChangesAsync(cancellationToken);
                    _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));
                    _db.UserYearAccess.Add(new UserYearAccess(user.Id, targetYr, true, true, utcNow));
                    createdUsers++;
                }
            }

            _db.AuditLogs.Add(new AuditLog(
                utcNow, actorId, _currentUser.Username, _currentUser.SessionId, null,
                "BulkImportOrganization", "Organization", null, null, null,
                summaryAr: $"استيراد جماعي للهيكل: {createdDepts} إدارة، {createdSecs} قسم، {createdEmps} موظف، {createdUsers} مستخدم"));

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });

        return Ok(new BulkImportResultDto(false, true, rows.Count, parsed.Count, errors, createdDepts, createdSecs, createdEmps, createdUsers, 0));
    }

    [HttpPost("external-entities")]
    [RequestSizeLimit(10_485_760)]
    public async Task<ActionResult<BulkImportResultDto>> ImportExternalEntities(
        IFormFile file,
        [FromQuery] bool dryRun = true,
        CancellationToken cancellationToken = default)
    {
        var rows = await ParseTabularRowsAsync(file, 7, cancellationToken);
        var errors = new List<ImportValidationError>();
        var existingCodes = (await _db.ExternalEntities.AsNoTracking().Select(e => e.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var parsed = new List<(string Code, string NameAr, string EntityTypeAr, string? GovAr, string? Phone, string? Email, string? Addr)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var rNum = i + 2;
            var c = rows[i];
            var code = c[0].Trim().ToUpperInvariant();
            var name = c[1].Trim();
            var type = string.IsNullOrWhiteSpace(c[2]) ? "جهة" : c[2].Trim();

            var valid = true;
            if (string.IsNullOrWhiteSpace(code)) { errors.Add(new(rNum, "الرمز", "رمز الجهة مطلوب.")); valid = false; }
            else if (existingCodes.Contains(code) || !seenCodes.Add(code)) { errors.Add(new(rNum, "الرمز", $"الرمز ({code}) مسجل مسبقاً أو مكرر.")); valid = false; }
            if (string.IsNullOrWhiteSpace(name)) { errors.Add(new(rNum, "اسم الجهة", "اسم الجهة مطلوب.")); valid = false; }

            if (valid)
            {
                parsed.Add((code, name, type, c[3], c[4], c[5], c[6]));
            }
        }

        if (dryRun || errors.Count > 0)
        {
            return Ok(new BulkImportResultDto(dryRun, false, rows.Count, parsed.Count, errors, 0, 0, 0, 0, 0));
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

            foreach (var item in parsed)
            {
                _db.ExternalEntities.Add(new ExternalEntity(
                    item.Code, item.NameAr, item.EntityTypeAr, item.GovAr, item.Phone, item.Email, item.Addr, utcNow, actorId));
            }

            _db.AuditLogs.Add(new AuditLog(
                utcNow, actorId, _currentUser.Username, _currentUser.SessionId, null,
                "BulkImportExternalEntities", nameof(ExternalEntity), null, null, null,
                summaryAr: $"استيراد جماعي لـ {parsed.Count} جهة خارجية"));

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });

        return Ok(new BulkImportResultDto(false, true, rows.Count, parsed.Count, errors, 0, 0, 0, 0, parsed.Count));
    }

    private const int MaxImportRows = 5000;
    private const long MaxUncompressedXlsxBytes = 50L * 1024 * 1024;
    private const int MaxZipEntries = 100;

    private static async Task<List<string[]>> ParseTabularRowsAsync(IFormFile file, int expectedColumns, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            throw new DomainRuleException("BR-IMPORT-EMPTY", "يرجى اختيار ملف استيراد غير فارغ.");
        }

        var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        if (ext is not (".csv" or ".xlsx"))
        {
            throw new DomainRuleException("BR-IMPORT-EXT", "يُسمح فقط بملفات Excel (.xlsx) أو CSV (.csv).");
        }

        var results = new List<string[]>();

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        ms.Position = 0;

        if (ext == ".csv")
        {
            using var reader = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var content = await reader.ReadToEndAsync(ct);
            var records = ParseCsvRecords(content);
            for (var i = 1; i < records.Count; i++)
            {
                if (results.Count >= MaxImportRows)
                {
                    throw new DomainRuleException("BR-IMPORT-MAX-ROWS", $"تجاوز الملف الحد الأقصى المسموح ({MaxImportRows} صف).");
                }
                var rawCols = records[i];
                var padded = new string[expectedColumns];
                for (var c = 0; c < expectedColumns; c++)
                {
                    padded[c] = c < rawCols.Count ? rawCols[c] : string.Empty;
                }
                if (padded.Any(x => !string.IsNullOrWhiteSpace(x))) results.Add(padded);
            }
            return results;
        }

        // Strict ZIP magic bytes check & zip-bomb mitigation for .xlsx
        var buf = ms.GetBuffer();
        if (ms.Length < 4 || buf[0] != 0x50 || buf[1] != 0x4B || buf[2] != 0x03 || buf[3] != 0x04)
        {
            throw new DomainRuleException("BR-IMPORT-MAGIC", "محتوى الملف لا يطابق صيغة Excel (.xlsx) الحقيقية.");
        }

        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true))
        {
            if (zip.Entries.Count > MaxZipEntries)
            {
                throw new DomainRuleException("BR-IMPORT-ZIP-BOMB", "ملف Excel يحتوي على عدد مفرط من العناصر الداخلية.");
            }
            long totalUncompressed = 0;
            foreach (var entry in zip.Entries)
            {
                totalUncompressed += Math.Max(0, entry.Length);
                if (totalUncompressed > MaxUncompressedXlsxBytes)
                {
                    throw new DomainRuleException("BR-IMPORT-ZIP-BOMB", "الحجم غير المضغوط لملف Excel يتجاوز الحد الآمن (50 ميجابايت).");
                }
            }
        }
        ms.Position = 0;

        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheets.First();
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        if (lastRow - 1 > MaxImportRows)
        {
            throw new DomainRuleException("BR-IMPORT-MAX-ROWS", $"تجاوز الملف الحد الأقصى المسموح ({MaxImportRows} صف).");
        }

        for (var r = 2; r <= lastRow; r++)
        {
            var rowValues = new string[expectedColumns];
            for (var c = 0; c < expectedColumns; c++)
            {
                rowValues[c] = ws.Cell(r, c + 1).GetString();
            }
            if (rowValues.Any(x => !string.IsNullOrWhiteSpace(x)))
            {
                results.Add(rowValues);
            }
        }
        return results;
    }

    private static List<List<string>> ParseCsvRecords(string content)
    {
        var records = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                {
                    i++;
                }
                row.Add(field.ToString());
                field.Clear();
                if (row.Any(c => !string.IsNullOrWhiteSpace(c)))
                {
                    records.Add(row);
                }
                row = [];
            }
            else
            {
                field.Append(ch);
            }
        }

        row.Add(field.ToString());
        if (row.Any(c => !string.IsNullOrWhiteSpace(c)))
        {
            records.Add(row);
        }

        return records;
    }
}
