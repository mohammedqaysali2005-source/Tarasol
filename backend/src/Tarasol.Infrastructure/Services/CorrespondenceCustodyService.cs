using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

public sealed class CorrespondenceCustodyService : ICorrespondenceCustodyService
{
    private readonly TarasolDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public CorrespondenceCustodyService(TarasolDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<Guid?> FindActiveDelegatorForHolderAsync(
        Guid? holderUserId,
        Guid? holderEmployeeId,
        Guid holderDepartmentId,
        DateTime utcNow,
        CancellationToken ct = default)
    {
        var callerUserId = _currentUser.UserId ?? Guid.Empty;
        if (callerUserId == Guid.Empty)
        {
            return null;
        }

        var delegations = await _db.AuthorityDelegations
            .AsNoTracking()
            .Where(d => d.DelegateUserId == callerUserId &&
                        d.DepartmentId == holderDepartmentId &&
                        !d.IsCancelled &&
                        d.IncludesRoutingReply &&
                        d.StartDateUtc <= utcNow &&
                        d.EndDateUtc >= utcNow)
            .Select(d => d.DelegatorUserId)
            .Distinct()
            .ToListAsync(ct);

        if (delegations.Count == 0)
        {
            return null;
        }

        var activeDelegators = await _db.Users
            .AsNoTracking()
            .Where(u => delegations.Contains(u.Id) && u.IsActive && !u.IsDeleted && u.Employee.IsActive)
            .Select(u => new { u.Id, u.EmployeeId })
            .ToListAsync(ct);

        if (holderUserId.HasValue)
        {
            var exactUser = activeDelegators.FirstOrDefault(u => u.Id == holderUserId.Value);
            if (exactUser is not null) return exactUser.Id;
        }

        if (holderEmployeeId.HasValue)
        {
            var exactEmp = activeDelegators.FirstOrDefault(u => u.EmployeeId == holderEmployeeId.Value);
            if (exactEmp is not null) return exactEmp.Id;
        }

        // Only match dept-level delegation when holder has no specific user/employee
        if (!holderUserId.HasValue && !holderEmployeeId.HasValue)
        {
            return activeDelegators.FirstOrDefault()?.Id;
        }

        return null;
    }

    public async Task<Guid?> EnsureCallerIsHolderOrDelegateAsync(
        Correspondence correspondence,
        DateTime utcNow,
        CancellationToken ct = default)
    {
        if (correspondence.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVE-IMMUTABLE", "المعاملة مؤرشفة أو منتهية ولا تقبل أي إجراء.");
        }

        if (correspondence.WaitingBatchGroupId.HasValue)
        {
            var waitMsg = correspondence.WaitingMode switch
            {
                RoutingMode.SharedNeedsReply => "المعاملة بانتظار اكتمال ردود الجهات المحال إليها؛ لا تملك أي إجراء حالياً.",
                RoutingMode.SharedForInfo => "أُحيلت المعاملة للاطلاع؛ لا يملك المُحيل أي إجراء بعد إرسالها.",
                RoutingMode.InternalAssignment => "المعاملة مكلَّف بها موظف داخل الجهة وبانتظار رده.",
                _ => "المعاملة قيد الانتظار حالياً ولا تقبل أي إجراء."
            };
            throw new ForbiddenAccessException("BR-HOLDER-WAITING", waitMsg);
        }

        var callerUserId = _currentUser.UserId ?? Guid.Empty;
        var callerEmpId = _currentUser.EmployeeId ?? Guid.Empty;
        var callerDeptId = _currentUser.DepartmentId ?? Guid.Empty;

        var isDirectHolder =
            (correspondence.CurrentHolderUserId.HasValue && correspondence.CurrentHolderUserId.Value == callerUserId) ||
            (correspondence.CurrentHolderEmployeeId.HasValue && callerEmpId != Guid.Empty && correspondence.CurrentHolderEmployeeId.Value == callerEmpId) ||
            (!correspondence.CurrentHolderUserId.HasValue && !correspondence.CurrentHolderEmployeeId.HasValue &&
             correspondence.CurrentHolderDepartmentId.HasValue && correspondence.CurrentHolderDepartmentId.Value == callerDeptId);

        if (isDirectHolder)
        {
            return null;
        }

        if (correspondence.CurrentHolderDepartmentId.HasValue)
        {
            var delegatorId = await FindActiveDelegatorForHolderAsync(
                correspondence.CurrentHolderUserId,
                correspondence.CurrentHolderEmployeeId,
                correspondence.CurrentHolderDepartmentId.Value,
                utcNow,
                ct);
            if (delegatorId.HasValue)
            {
                return delegatorId.Value;
            }
        }

        throw new ForbiddenAccessException("BR-HOLDER-ONLY", "انتهت مسؤوليتك عن هذه المعاملة أو أنها ليست بعهدتك حالياً؛ لا يمكن تنفيذ هذا الإجراء إلا ممن هي في مسؤوليته.");
    }

    public async Task<Guid?> EnsureCallerIsRoutingRecipientOrDelegateAsync(
        CorrespondenceRouting routing,
        DateTime utcNow,
        CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        var secId = _currentUser.SectionId ?? Guid.Empty;

        var directMatch = routing.ToEmployeeId.HasValue
            ? empId != Guid.Empty && routing.ToEmployeeId.Value == empId
            : routing.ToSectionId.HasValue
                ? deptId == routing.ToDepartmentId && secId == routing.ToSectionId.Value
                : deptId == routing.ToDepartmentId;

        if (directMatch)
        {
            return null;
        }

        Guid? targetUserId = null;
        if (routing.ToEmployeeId.HasValue)
        {
            targetUserId = await _db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == routing.ToEmployeeId.Value && u.IsActive && !u.IsDeleted)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync(ct);
        }

        var delegatorId = await FindActiveDelegatorForHolderAsync(
            targetUserId,
            routing.ToEmployeeId,
            routing.ToDepartmentId,
            utcNow,
            ct);

        if (delegatorId.HasValue)
        {
            return delegatorId.Value;
        }

        throw new ForbiddenAccessException("BR-ROUTE-OWNER", "هذا الإجراء متاح فقط للجهة أو الموظف المحال إليه أو مفوَّضه النشط.");
    }

    public async Task<ResolvedRoutingRecipient> ResolveRecipientAsync(
        Guid toDepartmentId,
        Guid? toSectionId,
        Guid? toEmployeeId,
        CancellationToken ct = default)
    {
        var dept = await _db.Departments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == toDepartmentId && d.IsActive, ct)
            ?? throw new NotFoundException(nameof(Department), toDepartmentId);

        Section? section = null;
        if (toSectionId.HasValue)
        {
            section = await _db.Sections
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == toSectionId.Value && s.DepartmentId == toDepartmentId && s.IsActive, ct)
                ?? throw new DomainRuleException("BR-ORG-SECTION", "القسم المختار لا يتبع الإدارة المحددة أو غير نشط.");
        }

        Guid resolvedEmpId;
        if (toEmployeeId.HasValue)
        {
            var emp = await _db.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == toEmployeeId.Value && e.DepartmentId == toDepartmentId && e.IsActive, ct)
                ?? throw new DomainRuleException("BR-ORG-EMP", "الموظف المحال إليه لا يتبع الإدارة المحددة أو غير نشط.");
            resolvedEmpId = emp.Id;
        }
        else if (section?.HeadEmployeeId is Guid secHeadEmpId && await IsEmployeeActiveAndEligibleAsync(secHeadEmpId, ct))
        {
            resolvedEmpId = secHeadEmpId;
        }
        else if (dept.ManagerEmployeeId is Guid deptMgrEmpId && await IsEmployeeActiveAndEligibleAsync(deptMgrEmpId, ct))
        {
            resolvedEmpId = deptMgrEmpId;
        }
        else
        {
            throw new DomainRuleException(
                "BR-NO-MANAGER",
                $"لا يوجد مدير معيّن ونشط لجهة «{(section is not null ? section.NameAr : dept.NameAr)}» حالياً — اختر موظفاً محدداً أو عيّن مديراً من لوحة التحكم.");
        }

        var userRow = await _db.Users
            .AsNoTracking()
            .Include(u => u.Employee)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.EmployeeId == resolvedEmpId && u.IsActive && !u.IsDeleted, ct);

        if (userRow is null)
        {
            throw new DomainRuleException(
                "BR-NO-MANAGER",
                $"المسؤول المعيّن لجهة «{(section is not null ? section.NameAr : dept.NameAr)}» لا يملك حساباً نشطاً في النظام.");
        }

        OrgSafeguardPolicy.EnsureUserIsInboxEligible(userRow);

        return new ResolvedRoutingRecipient(
            dept.Id,
            section?.Id,
            userRow.EmployeeId,
            userRow.Id,
            userRow.Employee.FullNameAr,
            dept.NameAr,
            userRow.RoleTemplate.Code);
    }

    private async Task<bool> IsEmployeeActiveAndEligibleAsync(Guid employeeId, CancellationToken ct)
    {
        return await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.EmployeeId == employeeId &&
                           u.IsActive &&
                           !u.IsDeleted &&
                           !u.ExcludeFromInboxes &&
                           u.Employee.IsActive, ct);
    }

    public async Task EnsureRoutingRuleAllowedAsync(
        Guid fromDepartmentId,
        string? fromRoleCode,
        Guid toDepartmentId,
        string? toRoleCode,
        RoutingMode mode,
        CancellationToken ct = default)
    {
        var rules = await _db.RoutingRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        if (!RoutingWorkflowPolicy.EvaluateRoutingAllowed(rules, fromDepartmentId, fromRoleCode, toDepartmentId, toRoleCode, mode))
        {
            var modeLabel = RoutingWorkflowPolicy.GetRoutingModeLabelAr(mode);
            throw new ForbiddenAccessException(
                "BR-ROUTING-RULE-DENIED",
                $"لا تسمح قواعد الإحالة المضبوطة في لوحة التحكم بتنفيذ «{modeLabel}» من جهتك إلى الجهة المختارة.");
        }
    }

    public async Task<bool> CanUserAssignInternallyAsync(
        Guid userId,
        Guid departmentId,
        string? roleCode,
        CancellationToken ct = default)
    {
        var matchingRules = await _db.TrackingRules
            .AsNoTracking()
            .Where(r => r.IsActive &&
                        (r.UserId == userId ||
                         (r.DepartmentId == departmentId && r.UserId == null && r.RoleCode == null) ||
                         (r.RoleCode != null && r.RoleCode == roleCode && r.UserId == null)))
            .ToListAsync(ct);

        if (matchingRules.Count > 0)
        {
            // Explicit user rule overrides role/department rule
            var userSpecific = matchingRules.FirstOrDefault(r => r.UserId == userId);
            if (userSpecific is not null) return userSpecific.CanAssignInternally;
            return matchingRules.Any(r => r.CanAssignInternally);
        }

        if (roleCode is RoleCodes.DepartmentManager or RoleCodes.ExecutiveLeadership)
        {
            return true;
        }

        var empId = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync(ct);

        return await _db.Departments.AsNoTracking()
            .AnyAsync(d => d.Id == departmentId && d.ManagerEmployeeId == empId, ct);
    }

    public async Task<bool> CanUserViewFullTimelineAsync(
        Guid correspondenceId,
        Guid userId,
        CancellationToken ct = default)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.Employee)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive && !u.IsDeleted, ct);

        if (user is null) return false;

        // Upper management / General managers / System Admin see full timelines within secrecy clearance
        if (user.RoleTemplate.Code is RoleCodes.ExecutiveLeadership or RoleCodes.ItSystemAdmin ||
            user.RlsScopeLevel is RlsScopeLevel.AuthorityWide or RlsScopeLevel.DepartmentAndChildren)
        {
            return true;
        }

        // Admin-configured tracking rule grant
        var hasTrackingGrant = await _db.TrackingRules
            .AsNoTracking()
            .AnyAsync(r => r.IsActive && r.CanViewAllTimelines &&
                           (r.UserId == userId ||
                            (r.DepartmentId == user.Employee.DepartmentId && r.UserId == null && r.RoleCode == null) ||
                            (r.RoleCode != null && r.RoleCode == user.RoleTemplate.Code && r.UserId == null)),
                ct);
        if (hasTrackingGrant) return true;

        // Creator or anyone who referred it sees full timeline
        var corr = await _db.Correspondences.AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new { c.RegisteredByUserId, c.CurrentHolderUserId, c.CurrentHolderEmployeeId, c.WaitingReturnToUserId })
            .FirstOrDefaultAsync(ct);

        if (corr is null) return false;
        if (corr.RegisteredByUserId == userId ||
            corr.CurrentHolderUserId == userId ||
            corr.CurrentHolderEmployeeId == user.EmployeeId ||
            corr.WaitingReturnToUserId == userId)
        {
            return true;
        }

        var passedThrough = await _db.CorrespondenceRoutings.AsNoTracking()
            .AnyAsync(r => r.CorrespondenceId == correspondenceId &&
                           (r.FromUserId == userId || r.FromDepartmentId == user.Employee.DepartmentId), ct);
        return passedThrough;
    }

    public async Task<string?> GetUserDisplayNameAsync(Guid? userId, CancellationToken ct = default)
    {
        if (!userId.HasValue || userId.Value == Guid.Empty) return null;
        return await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId.Value)
            .Select(u => u.Employee.FullNameAr)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> GetEligibleDepartmentIdsForCallerAsync(
        Guid fromDepartmentId,
        string? fromRoleCode,
        RoutingMode mode,
        CancellationToken ct = default)
    {
        var depts = await _db.Departments.AsNoTracking().Where(d => d.IsActive).Select(d => d.Id).ToListAsync(ct);
        var rules = await _db.RoutingRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        return depts
            .Where(toDeptId => RoutingWorkflowPolicy.EvaluateRoutingAllowed(rules, fromDepartmentId, fromRoleCode, toDeptId, null, mode))
            .ToList();
    }
}
