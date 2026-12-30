using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/governance")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminGovernanceController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminGovernanceController(TarasolDbContext db, IServerClock clock, ICurrentUserService currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record CreateDepartmentRequest(string Code, string NameAr, Guid? ParentDepartmentId, int DisplayOrder);
    public sealed record UpdateDepartmentRequest(string NameAr, Guid? ParentDepartmentId, Guid? ManagerEmployeeId, int DisplayOrder, bool IsActive = true);
    public sealed record CreateSectionRequest(Guid DepartmentId, string Code, string NameAr, int DisplayOrder);
    public sealed record UpdateSectionRequest(Guid DepartmentId, string NameAr, Guid? HeadEmployeeId, int DisplayOrder, bool IsActive = true);
    public sealed record CreateChangeRequestBody(ChangeRequestType RequestType, string TargetEntityName, string? TargetEntityId, string PayloadJson, string? PreviousSnapshotJson, string JustificationAr);
    public sealed record ReviewChangeRequestBody(string? ReviewNotesAr);
    public sealed record CreatePermissionOverrideBody(Guid UserId, Guid PermissionId, bool IsGranted, string ReasonAr, DateTimeOffset? ExpiresAtUtc);

    [HttpGet("departments")]
    public async Task<IActionResult> ListDepartments(CancellationToken cancellationToken)
        => Ok(await _db.Departments.AsNoTracking().OrderBy(d => d.DisplayOrder).Select(d => new
        {
            d.Id,
            d.Code,
            d.NameAr,
            d.ParentDepartmentId,
            d.ManagerEmployeeId,
            d.DisplayOrder,
            d.IsActive,
            SectionCount = d.Sections.Count(s => !s.IsDeleted),
            EmployeeCount = d.Employees.Count(e => !e.IsDeleted && e.IsActive),
            Sections = d.Sections
                .Where(s => !s.IsDeleted)
                .OrderBy(s => s.DisplayOrder)
                .Select(s => new
                {
                    s.Id,
                    s.DepartmentId,
                    s.Code,
                    s.NameAr,
                    s.HeadEmployeeId,
                    s.DisplayOrder,
                    s.IsActive,
                    EmployeeCount = s.Employees.Count(e => !e.IsDeleted && e.IsActive)
                }).ToList()
        }).ToListAsync(cancellationToken));

    [HttpPost("departments")]
    public async Task<IActionResult> CreateDepartment([FromBody] CreateDepartmentRequest req, CancellationToken cancellationToken)
    {
        var dept = new Department(req.Code, req.NameAr, req.ParentDepartmentId, req.DisplayOrder, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.Departments.Add(dept);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { dept.Id, dept.Code, dept.NameAr, dept.ParentDepartmentId });
    }

    [HttpPut("departments/{id:guid}")]
    public async Task<IActionResult> UpdateDepartment(Guid id, [FromBody] UpdateDepartmentRequest req, CancellationToken cancellationToken)
    {
        var dept = await _db.Departments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Department), id);

        if (req.ParentDepartmentId.HasValue)
        {
            if (req.ParentDepartmentId.Value == id)
            {
                throw new DomainRuleException("BR-ORG-CYCLE", "لا يمكن جعل الإدارة أباً لنفسها.");
            }

            var parents = await _db.Departments
                .AsNoTracking()
                .ToDictionaryAsync(d => d.Id, d => d.ParentDepartmentId, cancellationToken);

            Guid? cursor = req.ParentDepartmentId;
            var guard = 0;
            while (cursor.HasValue && guard++ < 64)
            {
                if (cursor.Value == id)
                {
                    throw new DomainRuleException("BR-ORG-CYCLE", "لا يمكن ربط الإدارة بإدارة فرعية تابعة لها (دورة هرمية مغلقة).");
                }
                parents.TryGetValue(cursor.Value, out cursor);
            }
        }

        if (dept.IsActive && !req.IsActive)
        {
            var childCount = await _db.Departments.CountAsync(d => d.ParentDepartmentId == id && d.IsActive, cancellationToken);
            var empCount = await _db.Employees.CountAsync(e => e.DepartmentId == id && e.IsActive, cancellationToken);
            var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerDepartmentId == id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, cancellationToken);
            OrgSafeguardPolicy.EnsureCanDeactivateDepartment(childCount, empCount, openCorrCount);
        }

        dept.UpdateDetails(req.NameAr, req.ParentDepartmentId, req.ManagerEmployeeId, req.DisplayOrder, req.IsActive, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("departments/{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateDepartment(Guid id, CancellationToken cancellationToken)
    {
        var dept = await _db.Departments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Department), id);

        var childCount = await _db.Departments.CountAsync(d => d.ParentDepartmentId == id && d.IsActive, cancellationToken);
        var empCount = await _db.Employees.CountAsync(e => e.DepartmentId == id && e.IsActive, cancellationToken);
        var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerDepartmentId == id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, cancellationToken);

        OrgSafeguardPolicy.EnsureCanDeactivateDepartment(childCount, empCount, openCorrCount);

        dept.UpdateDetails(dept.NameAr, dept.ParentDepartmentId, dept.ManagerEmployeeId, dept.DisplayOrder, false, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("sections")]
    public async Task<IActionResult> CreateSection([FromBody] CreateSectionRequest req, CancellationToken cancellationToken)
    {
        var sec = new Section(req.DepartmentId, req.Code, req.NameAr, req.DisplayOrder, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.Sections.Add(sec);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { sec.Id, sec.Code, sec.NameAr });
    }

    [HttpPut("sections/{id:guid}")]
    public async Task<IActionResult> UpdateSection(Guid id, [FromBody] UpdateSectionRequest req, CancellationToken cancellationToken)
    {
        var sec = await _db.Sections.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Section), id);

        if (!await _db.Departments.AsNoTracking().AnyAsync(d => d.Id == req.DepartmentId && d.IsActive, cancellationToken))
        {
            throw new NotFoundException(nameof(Department), req.DepartmentId);
        }

        if (sec.IsActive && !req.IsActive)
        {
            var empCount = await _db.Employees.CountAsync(e => e.SectionId == id && e.IsActive, cancellationToken);
            var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerSectionId == id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, cancellationToken);
            OrgSafeguardPolicy.EnsureCanDeactivateSection(empCount, openCorrCount);
        }

        sec.UpdateDetails(req.DepartmentId, req.NameAr, req.HeadEmployeeId, req.DisplayOrder, req.IsActive, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("install-starter-templates")]
    public async Task<IActionResult> InstallStarterTemplates([FromServices] DemoDataSeeder starterSeeder, CancellationToken cancellationToken)
    {
        await starterSeeder.InstallStarterTemplatesAsync(_currentUser.UserId, cancellationToken);
        return Ok(new { installed = true });
    }

    [HttpPost("sections/{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateSection(Guid id, CancellationToken cancellationToken)
    {
        var sec = await _db.Sections.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Section), id);

        var empCount = await _db.Employees.CountAsync(e => e.SectionId == id && e.IsActive, cancellationToken);
        var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerSectionId == id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, cancellationToken);

        OrgSafeguardPolicy.EnsureCanDeactivateSection(empCount, openCorrCount);

        sec.UpdateDetails(sec.NameAr, sec.HeadEmployeeId, sec.DisplayOrder, false, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("change-requests")]
    public async Task<IActionResult> ListChangeRequests(CancellationToken cancellationToken)
    {
        var items = await _db.GovernanceChangeRequests.AsNoTracking().OrderByDescending(c => c.RequestedAtUtc).ToListAsync(cancellationToken);
        var userIds = items.Select(c => c.RequestedByUserId).Distinct().ToList();
        var userNames = await _db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, FullName = u.Employee.FullNameAr })
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        return Ok(items.Select(c => new
        {
            c.Id,
            c.RequestNumber,
            c.RequestType,
            c.TargetEntityName,
            c.TargetEntityId,
            c.RequestedByUserId,
            RequestedByNameAr = userNames.GetValueOrDefault(c.RequestedByUserId, "مسؤول"),
            c.RequestedAtUtc,
            PayloadJson = Infrastructure.Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(c.PayloadJson),
            PreviousSnapshotJson = string.IsNullOrWhiteSpace(c.PreviousSnapshotJson) ? null : Infrastructure.Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(c.PreviousSnapshotJson),
            c.JustificationAr,
            c.Status,
            c.ReviewedByUserId,
            c.ReviewedAtUtc,
            c.ReviewNotesAr
        }));
    }

    [HttpPost("change-requests")]
    public async Task<IActionResult> CreateChangeRequest(
        [FromBody] CreateChangeRequestBody req,
        [FromServices] IPasswordHasher passwordHasher,
        CancellationToken cancellationToken)
    {
        var sanitizedPayload = req.PayloadJson;
        if (req.RequestType == ChangeRequestType.UserCreate && !string.IsNullOrWhiteSpace(req.PayloadJson))
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(req.PayloadJson)?.AsObject();
            if (node is not null)
            {
                var pwdKey = node.Select(kv => kv.Key)
                    .FirstOrDefault(k => string.Equals(k, "initialPassword", StringComparison.OrdinalIgnoreCase) || string.Equals(k, "password", StringComparison.OrdinalIgnoreCase));
                if (pwdKey is not null)
                {
                    var rawPwd = node[pwdKey]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(rawPwd))
                    {
                        PasswordComplexityPolicy.EnsureValid(rawPwd, PasswordComplexityPolicy.DefaultMinLength);
                        var (hash, salt) = passwordHasher.HashPassword(rawPwd);
                        node.Remove(pwdKey);
                        node["passwordHash"] = hash;
                        node["passwordSaltBase64"] = Convert.ToBase64String(salt);
                        sanitizedPayload = node.ToJsonString();
                    }
                }
            }
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var num = $"CHG-{utcNow:yyyyMMdd}-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4))}";
        var item = new GovernanceChangeRequest(
            num, req.RequestType, req.TargetEntityName, req.TargetEntityId,
            _currentUser.UserId ?? Guid.Empty, sanitizedPayload, req.PreviousSnapshotJson,
            req.JustificationAr, utcNow);

        _db.GovernanceChangeRequests.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new
        {
            item.Id,
            item.RequestNumber,
            item.RequestType,
            item.TargetEntityName,
            item.TargetEntityId,
            item.RequestedByUserId,
            item.RequestedAtUtc,
            PayloadJson = Infrastructure.Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(item.PayloadJson),
            PreviousSnapshotJson = string.IsNullOrWhiteSpace(item.PreviousSnapshotJson) ? null : Infrastructure.Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(item.PreviousSnapshotJson),
            item.JustificationAr,
            item.Status
        });
    }

    [HttpPost("change-requests/{id:guid}/approve")]
    public async Task<IActionResult> ApproveChangeRequest(
        Guid id,
        [FromBody] ReviewChangeRequestBody? body,
        [FromServices] Infrastructure.Services.IChangeRequestExecutor executor,
        CancellationToken cancellationToken)
    {
        await executor.ExecuteAndApproveAsync(id, body?.ReviewNotesAr, cancellationToken);
        return NoContent();
    }

    [HttpPost("change-requests/{id:guid}/reject")]
    public async Task<IActionResult> RejectChangeRequest(Guid id, [FromBody] ReviewChangeRequestBody body, CancellationToken cancellationToken)
    {
        var item = await _db.GovernanceChangeRequests.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(GovernanceChangeRequest), id);

        item.Reject(_currentUser.UserId ?? Guid.Empty, body.ReviewNotesAr ?? "مرفوض", _clock.UtcNow.UtcDateTime);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("permission-overrides")]
    public async Task<IActionResult> ListOverrides([FromQuery] Guid? userId, CancellationToken cancellationToken)
    {
        var q = _db.UserPermissionOverrides.AsNoTracking();
        if (userId.HasValue) q = q.Where(o => o.UserId == userId.Value);
        return Ok(await q.Select(o => new { o.Id, o.UserId, Username = o.User.Username, o.PermissionId, PermissionCode = o.Permission.Code, o.IsGranted, o.ReasonAr, o.ExpiresAtUtc }).ToListAsync(cancellationToken));
    }

    [HttpPost("permission-overrides")]
    public async Task<IActionResult> UpsertOverride([FromBody] CreatePermissionOverrideBody body, CancellationToken cancellationToken)
    {
        await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, "منح/سحب استثناء صلاحية فردي", cancellationToken);
        var utcNow = _clock.UtcNow.UtcDateTime;
        var existing = await _db.UserPermissionOverrides.FirstOrDefaultAsync(o => o.UserId == body.UserId && o.PermissionId == body.PermissionId, cancellationToken);
        if (existing is not null)
        {
            existing.SoftDelete(utcNow, _currentUser.UserId ?? Guid.Empty);
            await _db.SaveChangesAsync(cancellationToken);
        }

        var ov = new UserPermissionOverride(
            body.UserId, body.PermissionId, body.IsGranted, body.ReasonAr,
            _currentUser.UserId ?? Guid.Empty, utcNow, body.ExpiresAtUtc?.UtcDateTime);
        _db.UserPermissionOverrides.Add(ov);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { ov.Id });
    }

    public sealed record AuthorityDelegationDto(
        Guid Id,
        Guid DelegatorUserId,
        string DelegatorNameAr,
        Guid DelegateUserId,
        string DelegateNameAr,
        Guid DepartmentId,
        string DepartmentNameAr,
        DateTimeOffset StartDateUtc,
        DateTimeOffset EndDateUtc,
        bool IncludesSigningAuthority,
        string ReasonAr,
        bool IsCancelled,
        DateTimeOffset? CancelledAtUtc,
        bool IncludesRoutingReply = true);

    public sealed record CreateDelegationRequest(
        Guid DelegatorUserId,
        Guid DelegateUserId,
        Guid DepartmentId,
        DateTimeOffset StartDateUtc,
        DateTimeOffset EndDateUtc,
        bool IncludesSigningAuthority,
        string ReasonAr,
        bool IncludesRoutingReply = true);

    [HttpGet("delegations")]
    [ProducesResponseType(typeof(IReadOnlyList<AuthorityDelegationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AuthorityDelegationDto>>> ListDelegations(CancellationToken cancellationToken)
        => Ok(await QueryDelegationDtosAsync(null, cancellationToken));

    [HttpPost("delegations")]
    [ProducesResponseType(typeof(AuthorityDelegationDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthorityDelegationDto>> CreateDelegation(
        [FromBody] CreateDelegationRequest req,
        CancellationToken cancellationToken)
    {
        if (req.DelegatorUserId == req.DelegateUserId)
        {
            throw new DomainRuleException("BR-DELEGATION-SELF", "لا يمكن أن يفوض المستخدم نفسه.");
        }

        if (req.EndDateUtc <= req.StartDateUtc)
        {
            throw new DomainRuleException("BR-DELEGATION-RANGE", "تاريخ نهاية التفويض يجب أن يكون بعد تاريخ البداية.");
        }

        var delegatorUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == req.DelegatorUserId && u.IsActive && !u.IsDeleted && u.Employee.IsActive, cancellationToken)
            ?? throw new NotFoundException("User", req.DelegatorUserId);

        var deptExists = await _db.Departments.AsNoTracking()
            .AnyAsync(d => d.Id == req.DepartmentId && d.IsActive, cancellationToken);
        if (!deptExists)
        {
            throw new NotFoundException(nameof(Department), req.DepartmentId);
        }

        if (req.IncludesSigningAuthority)
        {
            var delegatorProfile = await _db.UserSignatureProfiles.AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == delegatorUser.Id, cancellationToken);
            if (delegatorProfile is null || !delegatorProfile.IsSigningEnabled || delegatorProfile.CertificateStatus == SignatureCertificateStatus.Revoked)
            {
                throw new DomainRuleException("BR-DELEGATION-SIGN-PROFILE", "لا يمكن تفويض صلاحية التوقيع لأن المسؤول الموكِّل لا يملك شهادة توقيع نشطة.");
            }
        }

        var delegateUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == req.DelegateUserId && u.IsActive && !u.IsDeleted && u.Employee.IsActive, cancellationToken)
            ?? throw new NotFoundException("User", req.DelegateUserId);
        if (delegateUser.ExcludeFromInboxes)
        {
            throw new DomainRuleException("BR-DELEGATION-EXCLUDED", "لا يمكن تفويض حساب مستثنى من الصناديق التراسلية.");
        }

        var startUtc = req.StartDateUtc.UtcDateTime;
        var endUtc = req.EndDateUtc.UtcDateTime;
        var hasOverlap = await _db.AuthorityDelegations.AsNoTracking().AnyAsync(d =>
            d.DelegatorUserId == req.DelegatorUserId &&
            !d.IsCancelled &&
            d.StartDateUtc < endUtc &&
            d.EndDateUtc > startUtc,
            cancellationToken);
        if (hasOverlap)
        {
            throw new DomainRuleException("BR-DELEGATION-OVERLAP", "يوجد تفويض نشط آخر لنفس المسؤول يتداخل مع هذه الفترة الزمنية.");
        }

        var hasReverseOrChain = await _db.AuthorityDelegations.AsNoTracking().AnyAsync(d =>
            !d.IsCancelled &&
            d.StartDateUtc < endUtc &&
            d.EndDateUtc > startUtc &&
            (d.DelegateUserId == req.DelegatorUserId || d.DelegatorUserId == req.DelegateUserId),
            cancellationToken);
        if (hasReverseOrChain)
        {
            throw new DomainRuleException("BR-DELEGATION-CHAIN", "لا يُسمح بالتفويض المتسلسل أو العكسي المتداخل زمنياً (A→B→C أو A↔B).");
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var entity = new Tarasol.Domain.Entities.Core.AuthorityDelegation(
            req.DelegatorUserId,
            req.DelegateUserId,
            req.DepartmentId,
            startUtc,
            endUtc,
            req.IncludesSigningAuthority,
            req.ReasonAr,
            utcNow,
            _currentUser.UserId ?? Guid.Empty,
            req.IncludesRoutingReply);
        _db.AuthorityDelegations.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        var created = (await QueryDelegationDtosAsync(entity.Id, cancellationToken)).First();
        return Created($"/api/admin/governance/delegations/{entity.Id}", created);
    }

    private async Task<List<AuthorityDelegationDto>> QueryDelegationDtosAsync(Guid? filterId, CancellationToken cancellationToken)
    {
        var usersMap = await _db.Users.AsNoTracking()
            .Select(u => new { u.Id, u.Employee.FullNameAr })
            .ToDictionaryAsync(u => u.Id, u => u.FullNameAr, cancellationToken);
        var query = _db.AuthorityDelegations.AsNoTracking().Include(d => d.Department).AsQueryable();
        if (filterId.HasValue)
        {
            query = query.Where(d => d.Id == filterId.Value);
        }

        var items = await query.OrderByDescending(d => d.StartDateUtc).ToListAsync(cancellationToken);
        return items.Select(d => new AuthorityDelegationDto(
            d.Id,
            d.DelegatorUserId,
            usersMap.GetValueOrDefault(d.DelegatorUserId, "—"),
            d.DelegateUserId,
            usersMap.GetValueOrDefault(d.DelegateUserId, "—"),
            d.DepartmentId,
            d.Department.NameAr,
            new DateTimeOffset(d.StartDateUtc, TimeSpan.Zero),
            new DateTimeOffset(d.EndDateUtc, TimeSpan.Zero),
            d.IncludesSigningAuthority,
            d.ReasonAr,
            d.IsCancelled,
            d.CancelledAtUtc.HasValue ? new DateTimeOffset(d.CancelledAtUtc.Value, TimeSpan.Zero) : null,
            d.IncludesRoutingReply)).ToList();
    }

    [HttpPost("delegations/{id:guid}/cancel")]
    public async Task<IActionResult> CancelDelegation(Guid id, CancellationToken cancellationToken)
    {
        var item = await _db.AuthorityDelegations.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
            ?? throw new NotFoundException("AuthorityDelegation", id);
        if (item.IsCancelled)
        {
            throw new DomainRuleException("BR-DELEGATION-ALREADY-CANCELLED", "هذا التفويض ملغى مسبقاً.");
        }
        item.Cancel(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
