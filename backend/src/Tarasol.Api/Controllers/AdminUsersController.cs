using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminUsersController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationBroadcaster _broadcaster;
    private readonly ISignaturePkiService _pki;

    public AdminUsersController(
        TarasolDbContext db,
        IPasswordHasher passwordHasher,
        IServerClock clock,
        ICurrentUserService currentUser,
        INotificationBroadcaster broadcaster,
        ISignaturePkiService pki)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _currentUser = currentUser;
        _broadcaster = broadcaster;
        _pki = pki;
    }

    public sealed record AdminUserDto(
        Guid Id,
        Guid EmployeeId,
        string EmployeeNumber,
        string Username,
        string FullNameAr,
        string JobTitleAr,
        Guid DepartmentId,
        string DepartmentNameAr,
        Guid? SectionId,
        string? SectionNameAr,
        Guid RoleTemplateId,
        string RoleCode,
        string RoleNameAr,
        RlsScopeLevel RlsScopeLevel,
        SecrecyLevel MaxClearanceLevel,
        bool IsAdminAppAllowed,
        bool IsActive,
        bool MustChangePassword,
        bool ExcludeFromInboxes,
        int FailedLoginAttempts,
        DateTimeOffset? LockoutEndUtc,
        DateTimeOffset? LastLoginAtUtc,
        string ForensicTraceCode,
        bool IsSigningEnabled = false,
        byte SigningAuthorityLevel = 0,
        string? CertificateSerial = null,
        SignatureCertificateStatus CertificateStatus = SignatureCertificateStatus.PendingSetup,
        string? PrintedTitleAr = null,
        Guid? OfficialStampId = null,
        bool HasVisualSignature = false,
        bool MustChangeSigningPin = false);

    public sealed record CreateAdminUserRequest(
        string EmployeeNumber,
        string FullNameAr,
        string JobTitleAr,
        Guid DepartmentId,
        Guid? SectionId,
        string? Phone,
        string? Email,
        string Username,
        string InitialPassword,
        Guid RoleTemplateId,
        RlsScopeLevel RlsScopeLevel,
        SecrecyLevel MaxClearanceLevel,
        bool IsAdminAppAllowed,
        bool ExcludeFromInboxes,
        IReadOnlyList<short>? AllowedHijriYears,
        Guid? ExistingEmployeeId = null,
        bool IsSigningEnabled = false,
        byte SigningAuthorityLevel = 1,
        string? PrintedTitleAr = null,
        Guid? OfficialStampId = null,
        string? TemporarySigningPin = null,
        bool MustChangeSigningPin = true);

    public sealed record UpdateUserAccessRequest(
        Guid RoleTemplateId,
        RlsScopeLevel RlsScopeLevel,
        SecrecyLevel MaxClearanceLevel,
        bool IsAdminAppAllowed,
        bool IsActive,
        bool ExcludeFromInboxes,
        bool? IsSigningEnabled = null,
        byte? SigningAuthorityLevel = null,
        string? PrintedTitleAr = null,
        Guid? OfficialStampId = null,
        string? TemporarySigningPin = null,
        bool MustChangeSigningPin = true);

    public sealed record AdminResetPasswordRequest(string TemporaryPassword);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> List(CancellationToken cancellationToken)
        => Ok(await QueryUsersAsync(cancellationToken));

    private async Task<List<AdminUserDto>> QueryUsersAsync(CancellationToken cancellationToken)
    {
        var profiles = await _db.UserSignatureProfiles
            .AsNoTracking()
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        var users = await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.Username)
            .Select(u => new
            {
                u.Id,
                u.EmployeeId,
                u.Employee.EmployeeNumber,
                u.Username,
                u.Employee.FullNameAr,
                u.Employee.JobTitleAr,
                u.Employee.DepartmentId,
                DepartmentNameAr = u.Employee.Department.NameAr,
                u.Employee.SectionId,
                SectionNameAr = u.Employee.Section != null ? u.Employee.Section.NameAr : null,
                u.RoleTemplateId,
                RoleCode = u.RoleTemplate.Code,
                RoleNameAr = u.RoleTemplate.NameAr,
                u.RlsScopeLevel,
                u.MaxClearanceLevel,
                u.IsAdminAppAllowed,
                u.IsActive,
                u.MustChangePassword,
                u.ExcludeFromInboxes,
                u.FailedLoginAttempts,
                u.LockoutEndUtc,
                u.LastLoginAtUtc,
                u.ForensicTraceCode
            })
            .ToListAsync(cancellationToken);

        return users.Select(u =>
        {
            profiles.TryGetValue(u.Id, out var sig);
            return new AdminUserDto(
                u.Id, u.EmployeeId, u.EmployeeNumber, u.Username,
                u.FullNameAr, u.JobTitleAr,
                u.DepartmentId, u.DepartmentNameAr, u.SectionId, u.SectionNameAr,
                u.RoleTemplateId, u.RoleCode, u.RoleNameAr,
                u.RlsScopeLevel, u.MaxClearanceLevel, u.IsAdminAppAllowed,
                u.IsActive, u.MustChangePassword, u.ExcludeFromInboxes,
                u.FailedLoginAttempts,
                u.LockoutEndUtc.HasValue ? new DateTimeOffset(u.LockoutEndUtc.Value, TimeSpan.Zero) : null,
                u.LastLoginAtUtc.HasValue ? new DateTimeOffset(u.LastLoginAtUtc.Value, TimeSpan.Zero) : null,
                u.ForensicTraceCode,
                sig?.IsSigningEnabled ?? false,
                sig?.SigningAuthorityLevel ?? 0,
                sig?.CertificateSerial,
                sig?.CertificateStatus ?? SignatureCertificateStatus.PendingSetup,
                sig?.PrintedTitleAr,
                sig?.OfficialStampId,
                sig is not null && !string.IsNullOrWhiteSpace(sig.VisualSignaturePath),
                sig?.MustChangeSigningPin ?? false);
        }).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<AdminUserDto>> Create([FromBody] CreateAdminUserRequest req, CancellationToken cancellationToken)
    {
        PasswordComplexityPolicy.EnsureValid(req.InitialPassword, PasswordComplexityPolicy.DefaultMinLength);

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var role = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == req.RoleTemplateId, cancellationToken)
            ?? throw new NotFoundException(nameof(RoleTemplate), req.RoleTemplateId);

        var normalizedUsername = (req.Username ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedUsername) || normalizedUsername.Length > 80 || normalizedUsername.All(char.IsDigit))
        {
            throw new DomainRuleException("BR-USER-NAME", "اسم المستخدم غير صالح أو يتكون من أرقام فقط.");
        }
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == normalizedUsername, cancellationToken))
        {
            throw new DomainRuleException("BR-USER-DUP", $"اسم المستخدم ({normalizedUsername}) مستخدم بالفعل.");
        }
        if (!req.ExistingEmployeeId.HasValue)
        {
            if (!await _db.Departments.AsNoTracking().AnyAsync(d => d.Id == req.DepartmentId && d.IsActive, cancellationToken))
            {
                throw new NotFoundException(nameof(Department), req.DepartmentId);
            }
            if (req.SectionId.HasValue && !await _db.Sections.AsNoTracking().AnyAsync(s => s.Id == req.SectionId.Value && s.DepartmentId == req.DepartmentId && s.IsActive, cancellationToken))
            {
                throw new DomainRuleException("BR-USER-SECTION", "القسم المحدد لا يتبع الإدارة المختارة أو غير نشط.");
            }
            var empNum = (req.EmployeeNumber ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(empNum))
            {
                throw new DomainRuleException("BR-EMP-NUM", "الرقم الوظيفي مطلوب.");
            }
            if (await _db.Employees.IgnoreQueryFilters().AnyAsync(e => e.EmployeeNumber == empNum, cancellationToken))
            {
                throw new DomainRuleException("BR-EMP-DUP", $"الرقم الوظيفي ({empNum}) مسجل مسبقاً.");
            }
        }

        // M5-B03 / M7-B11: atomic transaction prevents orphan Employee/User rows if PKI provisioning fails
        Guid createdUserId = Guid.Empty;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

            Employee emp;
            if (req.ExistingEmployeeId.HasValue)
            {
                emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == req.ExistingEmployeeId.Value, cancellationToken)
                    ?? throw new NotFoundException(nameof(Employee), req.ExistingEmployeeId.Value);
                var alreadyHasUser = await _db.Users.AnyAsync(u => u.EmployeeId == emp.Id, cancellationToken);
                if (alreadyHasUser)
                {
                    throw new DomainRuleException("BR-USER-EMP-DUP", "هذا الموظف مرتبط بالفعل بحساب دخول آخر.");
                }
            }
            else
            {
                emp = new Employee(req.EmployeeNumber!.Trim(), req.FullNameAr, req.JobTitleAr, req.DepartmentId, req.SectionId, req.Phone, req.Email, utcNow, actorId);
                _db.Employees.Add(emp);
                await _db.SaveChangesAsync(cancellationToken);
            }

            var (hash, salt) = _passwordHasher.HashPassword(req.InitialPassword);
            var traceCode = ForensicTraceCodeGenerator.GenerateUnique();
            while (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.ForensicTraceCode == traceCode, cancellationToken))
            {
                traceCode = ForensicTraceCodeGenerator.GenerateUnique();
            }
            var user = new User(emp.Id, normalizedUsername, hash, salt, role.Id, req.RlsScopeLevel, req.MaxClearanceLevel, req.IsAdminAppAllowed, mustChangePassword: true, req.ExcludeFromInboxes, utcNow, actorId, traceCode);
            _db.Users.Add(user);
            await _db.SaveChangesAsync(cancellationToken);

            _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));
            var fallbackYear = await _db.FiscalHijriYears
                .Where(y => y.IsActive && !y.IsClosed)
                .Select(y => y.HijriYear)
                .FirstOrDefaultAsync(cancellationToken);
            var years = req.AllowedHijriYears is { Count: > 0 } ? req.AllowedHijriYears : [fallbackYear > 0 ? fallbackYear : (short)1448];
            foreach (var yr in years.Distinct())
            {
                _db.UserYearAccess.Add(new UserYearAccess(user.Id, yr, true, !req.ExcludeFromInboxes, utcNow));
            }

            await _db.SaveChangesAsync(cancellationToken);

            if (req.IsSigningEnabled)
            {
                await _pki.ProvisionOrUpdateUserProfileAsync(new ProvisionSignatureProfileCommand(
                    user.Id,
                    true,
                    req.SigningAuthorityLevel,
                    string.IsNullOrWhiteSpace(req.PrintedTitleAr) ? emp.JobTitleAr : req.PrintedTitleAr!,
                    req.OfficialStampId,
                    req.TemporarySigningPin,
                    req.MustChangeSigningPin), cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            createdUserId = user.Id;
        });

        var created = (await QueryUsersAsync(cancellationToken)).First(x => x.Id == createdUserId);
        return CreatedAtAction(nameof(List), created);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateAccess(Guid id, [FromBody] UpdateUserAccessRequest req, CancellationToken cancellationToken)
    {
        var user = await _db.Users
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(User), id);

        var newRole = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == req.RoleTemplateId, cancellationToken)
            ?? throw new NotFoundException(nameof(RoleTemplate), req.RoleTemplateId);

        var otherActiveItAdmins = await _db.Users.CountAsync(u =>
            u.Id != id &&
            u.IsActive &&
            u.IsAdminAppAllowed &&
            u.RoleTemplate.Code == RoleCodes.ItSystemAdmin,
            cancellationToken);

        OrgSafeguardPolicy.EnsureCanModifyAdminStatus(
            user,
            user.RoleTemplate.Code,
            newRole.Code,
            req.IsActive,
            req.IsAdminAppAllowed,
            otherActiveItAdmins);

        await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, $"تعديل صلاحيات أو حالة الحساب {user.Username}", cancellationToken);

        var previousRoleTemplateId = user.RoleTemplateId;
        var previousRlsScopeLevel = user.RlsScopeLevel;
        var previousMaxClearanceLevel = user.MaxClearanceLevel;
        var previousIsAdminAppAllowed = user.IsAdminAppAllowed;

        var utcNow = _clock.UtcNow.UtcDateTime;
        user.UpdateAccessPolicy(
            newRole.Id, req.RlsScopeLevel, req.MaxClearanceLevel, req.IsAdminAppAllowed,
            req.IsActive, req.ExcludeFromInboxes, utcNow, _currentUser.UserId);

        var accessChanged = !req.IsActive ||
            req.RoleTemplateId != previousRoleTemplateId ||
            req.RlsScopeLevel != previousRlsScopeLevel ||
            req.MaxClearanceLevel != previousMaxClearanceLevel ||
            req.IsAdminAppAllowed != previousIsAdminAppAllowed;

        if (accessChanged)
        {
            var sessions = await _db.UserSessions.Where(s => s.UserId == id && !s.IsRevoked).ToListAsync(cancellationToken);
            foreach (var s in sessions)
            {
                s.Revoke("تحديث حالة أو صلاحيات الحساب بواسطة إدارة تقنية المعلومات", utcNow);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (req.IsSigningEnabled.HasValue)
        {
            await _pki.ProvisionOrUpdateUserProfileAsync(new ProvisionSignatureProfileCommand(
                id,
                req.IsSigningEnabled.Value,
                req.SigningAuthorityLevel ?? 1,
                req.PrintedTitleAr ?? string.Empty,
                req.OfficialStampId,
                req.TemporarySigningPin,
                req.MustChangeSigningPin), cancellationToken);
        }

        if (accessChanged)
        {
            await _broadcaster.BroadcastToUserAsync(
                id,
                "SessionRevoked",
                new { reason = "تم تحديث حالة أو صلاحيات الحساب بواسطة إدارة تقنية المعلومات — يرجى إعادة تسجيل الدخول" },
                cancellationToken);
        }

        return NoContent();
    }

    public sealed record AdminSessionDto(
        Guid Id,
        Guid UserId,
        string Username,
        string ClientApp,
        string DeviceName,
        string IpAddress,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset LastActivityAtUtc);

    public sealed record UserYearAccessDto(short HijriYear, bool CanRead, bool CanRegister);
    public sealed record UpdateUserYearAccessRequest(IReadOnlyList<UserYearAccessDto> Years);

    [HttpGet("sessions")]
    public async Task<ActionResult<IReadOnlyList<AdminSessionDto>>> ListActiveSessions(CancellationToken cancellationToken)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        var sessions = await _db.UserSessions
            .AsNoTracking()
            .Where(s => !s.IsRevoked && s.RefreshTokenExpiresAtUtc > utcNow)
            .OrderByDescending(s => s.LastActivityAtUtc)
            .Select(s => new AdminSessionDto(
                s.Id,
                s.UserId,
                s.User.Username,
                s.ClientApp,
                s.DeviceName,
                s.IpAddress,
                new DateTimeOffset(s.CreatedAtUtc, TimeSpan.Zero),
                new DateTimeOffset(s.LastActivityAtUtc, TimeSpan.Zero)))
            .ToListAsync(cancellationToken);
        return Ok(sessions);
    }

    [HttpGet("{id:guid}/year-access")]
    public async Task<ActionResult<IReadOnlyList<UserYearAccessDto>>> GetUserYearAccess(Guid id, CancellationToken cancellationToken)
    {
        var exists = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == id, cancellationToken);
        if (!exists)
        {
            throw new NotFoundException(nameof(User), id);
        }

        var items = await _db.UserYearAccess
            .AsNoTracking()
            .Where(y => y.UserId == id)
            .OrderBy(y => y.HijriYear)
            .Select(y => new UserYearAccessDto(y.HijriYear, y.CanRead, y.CanRegister))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpPut("{id:guid}/year-access")]
    public async Task<IActionResult> UpdateUserYearAccess(Guid id, [FromBody] UpdateUserYearAccessRequest req, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(User), id);

        var utcNow = _clock.UtcNow.UtcDateTime;
        var existing = await _db.UserYearAccess.Where(y => y.UserId == id).ToListAsync(cancellationToken);
        var distinctYears = req.Years.GroupBy(x => x.HijriYear).Select(g => g.First()).ToList();
        var reqYearNums = distinctYears.Select(x => x.HijriYear).ToList();
        var existingYears = await _db.FiscalHijriYears.AsNoTracking()
            .Where(f => reqYearNums.Contains(f.HijriYear))
            .Select(f => f.HijriYear)
            .ToListAsync(cancellationToken);
        var missingYear = reqYearNums.FirstOrDefault(y => !existingYears.Contains(y));
        if (missingYear != 0)
        {
            throw new DomainRuleException("BR-FISCAL-YEAR-MISSING", $"السنة الهجرية ({missingYear}) غير معرّفة في النظام.");
        }

        _db.UserYearAccess.RemoveRange(existing);
        foreach (var y in distinctYears)
        {
            if (y.CanRead || y.CanRegister)
            {
                _db.UserYearAccess.Add(new UserYearAccess(user.Id, y.HijriYear, y.CanRead, y.CanRegister, utcNow));
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/unlock")]
    public async Task<IActionResult> Unlock(Guid id, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(User), id);

        user.Unlock(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] AdminResetPasswordRequest req, CancellationToken cancellationToken)
    {
        PasswordComplexityPolicy.EnsureValid(req.TemporaryPassword, PasswordComplexityPolicy.DefaultMinLength);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(User), id);

        var utcNow = _clock.UtcNow.UtcDateTime;
        var (hash, salt) = _passwordHasher.HashPassword(req.TemporaryPassword);
        user.ChangePassword(hash, salt, mustChangeOnNextLogin: true, utcNow, _currentUser.UserId);
        user.Unlock(utcNow, _currentUser.UserId ?? Guid.Empty);
        _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));

        var sessions = await _db.UserSessions.Where(s => s.UserId == id && !s.IsRevoked).ToListAsync(cancellationToken);
        foreach (var s in sessions)
        {
            s.Revoke("إعادة تعيين كلمة المرور إدارياً", utcNow);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _broadcaster.BroadcastToUserAsync(id, "SessionRevoked", new { userId = id, reason = "إعادة تعيين كلمة المرور إدارياً", serverTimestampUtc = _clock.UtcNow }, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/revoke-sessions")]
    public async Task<IActionResult> RevokeSessions(Guid id, CancellationToken cancellationToken)
    {
        if (!await _db.Users.AsNoTracking().AnyAsync(u => u.Id == id, cancellationToken))
        {
            throw new NotFoundException(nameof(User), id);
        }
        var utcNow = _clock.UtcNow.UtcDateTime;
        var sessions = await _db.UserSessions.Where(s => s.UserId == id && !s.IsRevoked).ToListAsync(cancellationToken);
        foreach (var s in sessions)
        {
            s.Revoke("إبطال فوري للجلسة من إدارة تقنية المعلومات", utcNow);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _broadcaster.BroadcastToUserAsync(id, "SessionRevoked", new { userId = id, reason = "إبطال فوري من المسؤول", serverTimestampUtc = _clock.UtcNow }, cancellationToken);
        return NoContent();
    }
}
