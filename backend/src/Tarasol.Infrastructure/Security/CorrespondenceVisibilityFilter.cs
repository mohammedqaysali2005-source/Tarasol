using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Security;

public sealed class CorrespondenceVisibilityFilter : ICorrespondenceVisibilityFilter
{
    private readonly TarasolDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock? _clock;

    public CorrespondenceVisibilityFilter(TarasolDbContext db, ICurrentUserService currentUser, IServerClock? clock = null)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<IQueryable<Correspondence>> ApplyVisibilityFilterAsync(
        IQueryable<Correspondence> query,
        CancellationToken cancellationToken = default)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId is null)
        {
            return query.Where(_ => false);
        }

        var userId = _currentUser.UserId.Value;
        var clearance = _currentUser.ClearanceLevel;
        var scope = (RlsScopeLevel)_currentUser.RlsScopeLevel;
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        var secId = _currentUser.SectionId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var utcNow = (_clock?.UtcNow ?? DateTimeOffset.UtcNow).UtcDateTime;

        var ownAllowedYears = await _db.UserYearAccess
            .AsNoTracking()
            .Where(y => y.UserId == userId && y.CanRead)
            .Select(y => y.HijriYear)
            .Distinct()
            .ToListAsync(cancellationToken);

        var activeDelegations = await _db.AuthorityDelegations
            .AsNoTracking()
            .Where(d => d.DelegateUserId == userId && !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= utcNow && d.EndDateUtc >= utcNow)
            .Select(d => new { d.DelegatorUserId, d.DepartmentId })
            .ToListAsync(cancellationToken);

        var delegatorScopes = new List<(Guid DelegatorUserId, Guid DelegatorEmpId, Guid DepartmentId, List<short> Years)>();
        if (activeDelegations.Count > 0)
        {
            var delegatorUserIds = activeDelegations.Select(d => d.DelegatorUserId).Distinct().ToList();
            var activeDelegators = await _db.Users
                .AsNoTracking()
                .Where(u => delegatorUserIds.Contains(u.Id) && u.IsActive && !u.IsDeleted && u.Employee.IsActive)
                .Select(u => new { u.Id, u.EmployeeId })
                .ToDictionaryAsync(u => u.Id, cancellationToken);

            var delegatorYears = await _db.UserYearAccess
                .AsNoTracking()
                .Where(y => delegatorUserIds.Contains(y.UserId) && y.CanRead)
                .GroupBy(y => y.UserId)
                .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.HijriYear).Distinct().ToList(), cancellationToken);

            foreach (var d in activeDelegations)
            {
                if (!activeDelegators.TryGetValue(d.DelegatorUserId, out var delegatorUser))
                {
                    continue;
                }

                // Do NOT leak delegator's current DepartmentId if the delegation is restricted to a different DepartmentId,
                // and keep delegator's readable years scoped strictly to that delegation predicate (never global).
                if (delegatorYears.TryGetValue(d.DelegatorUserId, out var yrs) && yrs.Count > 0)
                {
                    delegatorScopes.Add((d.DelegatorUserId, delegatorUser.EmployeeId, d.DepartmentId, yrs));
                }
            }
        }

        if (ownAllowedYears.Count == 0 && delegatorScopes.Count == 0)
        {
            return query.Where(_ => false);
        }

        var baseFiltered = query.Where(c => !c.IsDeleted && (byte)c.SecrecyLevel <= clearance);

        Expression<Func<Correspondence, bool>>? combined = null;

        var hasTrackingGrant = await _db.TrackingRules
            .AsNoTracking()
            .AnyAsync(r => r.IsActive && r.CanViewAllTimelines &&
                           (r.UserId == userId ||
                            (r.DepartmentId == deptId && r.UserId == null && r.RoleCode == null) ||
                            (r.RoleCode != null && r.RoleCode == _currentUser.RoleCode && r.UserId == null)),
                cancellationToken);

        if (ownAllowedYears.Count > 0)
        {
            Expression<Func<Correspondence, bool>> ownExpr;
            if (scope == RlsScopeLevel.AuthorityWide || hasTrackingGrant)
            {
                ownExpr = c => ownAllowedYears.Contains(c.HijriYear);
            }
            else if (scope == RlsScopeLevel.DepartmentAndChildren)
            {
                var visibleDeptIds = await GetDepartmentAndDescendantsAsync(deptId, cancellationToken);
                ownExpr = c => ownAllowedYears.Contains(c.HijriYear) && (
                    visibleDeptIds.Contains(c.OwnerDepartmentId) ||
                    (c.CurrentHolderDepartmentId.HasValue && visibleDeptIds.Contains(c.CurrentHolderDepartmentId.Value)) ||
                    c.CurrentHolderUserId == userId ||
                    c.WaitingReturnToUserId == userId ||
                    c.AssignedEmployeeId == empId ||
                    c.RegisteredByUserId == userId ||
                    c.Routings.Any(r => !r.IsDeleted && (
                        visibleDeptIds.Contains(r.ToDepartmentId) ||
                        visibleDeptIds.Contains(r.FromDepartmentId) ||
                        r.FromUserId == userId ||
                        r.ToEmployeeId == empId)));
            }
            else if (scope == RlsScopeLevel.Department)
            {
                ownExpr = c => ownAllowedYears.Contains(c.HijriYear) && (
                    c.OwnerDepartmentId == deptId ||
                    c.CurrentHolderDepartmentId == deptId ||
                    c.CurrentHolderUserId == userId ||
                    c.WaitingReturnToUserId == userId ||
                    c.AssignedEmployeeId == empId ||
                    c.RegisteredByUserId == userId ||
                    c.Routings.Any(r => !r.IsDeleted && (
                        r.ToDepartmentId == deptId ||
                        r.FromDepartmentId == deptId ||
                        r.FromUserId == userId ||
                        r.ToEmployeeId == empId)));
            }
            else
            {
                ownExpr = c => ownAllowedYears.Contains(c.HijriYear) && (
                    (c.OwnerDepartmentId == deptId && c.OwnerSectionId == secId) ||
                    (c.CurrentHolderDepartmentId == deptId && c.CurrentHolderSectionId == secId) ||
                    c.CurrentHolderUserId == userId ||
                    c.CurrentHolderEmployeeId == empId ||
                    c.WaitingReturnToUserId == userId ||
                    c.AssignedEmployeeId == empId ||
                    c.RegisteredByUserId == userId ||
                    c.Routings.Any(r => !r.IsDeleted && (
                        r.ToSectionId == secId ||
                        r.FromUserId == userId ||
                        r.ToEmployeeId == empId)));
            }

            combined = ownExpr;
        }

        foreach (var ds in delegatorScopes)
        {
            var dUserId = ds.DelegatorUserId;
            var dEmpId = ds.DelegatorEmpId;
            var dDeptId = ds.DepartmentId;
            var dYears = ds.Years;

            Expression<Func<Correspondence, bool>> delExpr = c =>
                dYears.Contains(c.HijriYear) && (
                    c.OwnerDepartmentId == dDeptId ||
                    (c.RegisteredByUserId == dUserId && c.OwnerDepartmentId == dDeptId) ||
                    (c.AssignedEmployeeId.HasValue && c.AssignedEmployeeId.Value == dEmpId && c.OwnerDepartmentId == dDeptId) ||
                    c.Routings.Any(r => !r.IsDeleted && (
                        r.ToDepartmentId == dDeptId ||
                        (r.ToEmployeeId.HasValue && r.ToEmployeeId.Value == dEmpId && r.ToDepartmentId == dDeptId))));

            combined = combined is null ? delExpr : OrElse(combined, delExpr);
        }

        return combined is null ? query.Where(_ => false) : baseFiltered.Where(combined);
    }

    private static Expression<Func<T, bool>> OrElse<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
    {
        var param = Expression.Parameter(typeof(T), "c");
        var leftBody = new ParameterReplaceVisitor(left.Parameters[0], param).Visit(left.Body)!;
        var rightBody = new ParameterReplaceVisitor(right.Parameters[0], param).Visit(right.Body)!;
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(leftBody, rightBody), param);
    }

    private sealed class ParameterReplaceVisitor(ParameterExpression oldParam, ParameterExpression newParam) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == oldParam ? newParam : base.VisitParameter(node);
    }

    public async Task<bool> CanAccessCorrespondenceAsync(Guid correspondenceId, CancellationToken cancellationToken = default)
    {
        var query = await ApplyVisibilityFilterAsync(_db.Correspondences.AsNoTracking(), cancellationToken);
        return await query.AnyAsync(c => c.Id == correspondenceId, cancellationToken);
    }

    private async Task<List<Guid>> GetDepartmentAndDescendantsAsync(Guid rootDeptId, CancellationToken ct)
    {
        if (rootDeptId == Guid.Empty)
        {
            return [];
        }

        var allDepts = await _db.Departments
            .AsNoTracking()
            .Select(d => new { d.Id, d.ParentDepartmentId })
            .ToListAsync(ct);

        var result = new HashSet<Guid> { rootDeptId };
        var added = true;
        while (added)
        {
            added = false;
            foreach (var d in allDepts)
            {
                if (d.ParentDepartmentId.HasValue && result.Contains(d.ParentDepartmentId.Value) && result.Add(d.Id))
                {
                    added = true;
                }
            }
        }

        return result.ToList();
    }
}
