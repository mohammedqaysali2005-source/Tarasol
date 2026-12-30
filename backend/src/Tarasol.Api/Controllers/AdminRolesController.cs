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
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/roles")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminRolesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminRolesController(TarasolDbContext db, IServerClock clock, ICurrentUserService currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record RoleMatrixUpdateItem(Guid PermissionId, bool IsGranted);
    public sealed record CreateRoleRequest(
        string Code,
        string NameAr,
        string DescriptionAr,
        RlsScopeLevel DefaultRlsScopeLevel,
        SecrecyLevel DefaultMaxClearance,
        bool IsAdminAppRole,
        IReadOnlyList<Guid>? PermissionIds = null);
    public sealed record UpdateRoleRequest(
        string NameAr,
        string DescriptionAr,
        RlsScopeLevel DefaultRlsScopeLevel,
        SecrecyLevel DefaultMaxClearance,
        bool IsAdminAppRole);

    [HttpGet]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken)
    {
        var roles = await _db.RoleTemplates
            .AsNoTracking()
            .OrderBy(r => r.Code)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.NameAr,
                r.DescriptionAr,
                r.DefaultRlsScopeLevel,
                r.DefaultMaxClearance,
                r.IsAdminAppRole,
                r.IsSystemBuiltIn,
                GrantedPermissionCodes = r.RolePermissions.Where(rp => rp.IsGranted).Select(rp => rp.Permission.Code).ToList()
            })
            .ToListAsync(cancellationToken);

        return Ok(roles);
    }

    [HttpPost]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest req, CancellationToken cancellationToken)
    {
        var code = req.Code.Trim();
        if (await _db.RoleTemplates.AnyAsync(r => r.Code == code, cancellationToken))
        {
            throw new DomainRuleException("BR-ROLE-DUP", $"يوجد دور مسبق بنفس الرمز البرمجي ({code}).");
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId;
        var role = new RoleTemplate(
            code,
            req.NameAr,
            req.DescriptionAr,
            req.DefaultRlsScopeLevel,
            req.DefaultMaxClearance,
            req.IsAdminAppRole,
            isSystemBuiltIn: false,
            utcNow,
            actorId);

        _db.RoleTemplates.Add(role);
        await _db.SaveChangesAsync(cancellationToken);

        var grantedSet = req.PermissionIds?.ToHashSet() ?? [];
        var allPermissions = await _db.Permissions.AsNoTracking().ToListAsync(cancellationToken);
        foreach (var perm in allPermissions)
        {
            _db.RolePermissions.Add(new RolePermission(role.Id, perm.Id, grantedSet.Contains(perm.Id)));
        }
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetRoles), new { id = role.Id }, new
        {
            role.Id,
            role.Code,
            role.NameAr,
            role.DescriptionAr,
            role.DefaultRlsScopeLevel,
            role.DefaultMaxClearance,
            role.IsAdminAppRole,
            role.IsSystemBuiltIn
        });
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateRole(Guid id, [FromBody] UpdateRoleRequest req, CancellationToken cancellationToken)
    {
        var role = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(RoleTemplate), id);

        if (role.Code == RoleCodes.ItSystemAdmin && !req.IsAdminAppRole)
        {
            throw new DomainRuleException("BR-ROLE-ADMIN", "يُمنع سحب صلاحية الدخول لبوابة تقنية المعلومات عن الدور الإداري الأساسي ItSystemAdmin.");
        }

        await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, $"تعديل قالب الدور {role.Code}", cancellationToken);

        role.Update(
            req.NameAr,
            req.DescriptionAr,
            req.DefaultRlsScopeLevel,
            req.DefaultMaxClearance,
            req.IsAdminAppRole,
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId);

        await EnqueuePermissionsUpdatedAsync(id, $"تحديث قالب الدور {role.Code}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteRole(Guid id, CancellationToken cancellationToken)
    {
        var role = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(RoleTemplate), id);

        if (role.IsSystemBuiltIn)
        {
            throw new DomainRuleException("BR-ROLE-BUILTIN", "لا يمكن حذف قالب الدور المحمي الخاص بنظام تقنية المعلومات.");
        }

        var inUse = await _db.Users.AnyAsync(u => u.RoleTemplateId == id && u.IsActive, cancellationToken);
        if (inUse)
        {
            throw new DomainRuleException("BR-ROLE-IN-USE", "لا يمكن حذف الدور لأنه مرتبط بمستخدمين نشطين حالياً.");
        }

        await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, $"حذف قالب الدور {role.Code}", cancellationToken);

        role.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("permissions")]
    public async Task<IActionResult> GetPermissions(CancellationToken cancellationToken)
    {
        var perms = await _db.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Tab).ThenBy(p => p.Action)
            .ToListAsync(cancellationToken);
        return Ok(perms);
    }

    [HttpPut("{roleId:guid}/permissions")]
    public async Task<IActionResult> UpdateRolePermissions(Guid roleId, [FromBody] IReadOnlyList<RoleMatrixUpdateItem> items, CancellationToken cancellationToken)
    {
        var role = await _db.RoleTemplates.Include(r => r.RolePermissions).FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken)
            ?? throw new NotFoundException(nameof(RoleTemplate), roleId);

        await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, $"تعديل مصفوفة صلاحيات الدور {role.Code}", cancellationToken);

        foreach (var item in items)
        {
            var existing = role.RolePermissions.FirstOrDefault(rp => rp.PermissionId == item.PermissionId);
            if (existing is not null)
            {
                existing.SetGranted(item.IsGranted);
            }
            else
            {
                _db.RolePermissions.Add(new RolePermission(roleId, item.PermissionId, item.IsGranted));
            }
        }

        await EnqueuePermissionsUpdatedAsync(roleId, $"تحديث صلاحيات الدور {role.Code}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task EnqueuePermissionsUpdatedAsync(Guid roleId, string reason, CancellationToken ct)
    {
        var userIds = await _db.Users.AsNoTracking()
            .Where(u => u.RoleTemplateId == roleId && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);
        var nowUtc = _clock.UtcNow.UtcDateTime;
        foreach (var uid in userIds)
        {
            _db.OutboxMessages.Add(new Domain.Entities.Ops.OutboxMessage(
                nowUtc,
                "PermissionsUpdated",
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    TargetUserId = uid.ToString(),
                    reason,
                    serverTimestampUtc = _clock.UtcNow
                })));
        }
    }
}
