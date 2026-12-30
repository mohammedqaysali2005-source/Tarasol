using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;

namespace Tarasol.Application.Common.Interfaces;

public sealed record ResolvedRoutingRecipient(
    Guid DepartmentId,
    Guid? SectionId,
    Guid EmployeeId,
    Guid UserId,
    string FullNameAr,
    string DepartmentNameAr,
    string? RoleCode);

public interface ICorrespondenceCustodyService
{
    Task<Guid?> FindActiveDelegatorForHolderAsync(
        Guid? holderUserId,
        Guid? holderEmployeeId,
        Guid holderDepartmentId,
        DateTime utcNow,
        CancellationToken ct = default);

    Task<Guid?> EnsureCallerIsHolderOrDelegateAsync(
        Correspondence correspondence,
        DateTime utcNow,
        CancellationToken ct = default);

    Task<Guid?> EnsureCallerIsRoutingRecipientOrDelegateAsync(
        CorrespondenceRouting routing,
        DateTime utcNow,
        CancellationToken ct = default);

    Task<ResolvedRoutingRecipient> ResolveRecipientAsync(
        Guid toDepartmentId,
        Guid? toSectionId,
        Guid? toEmployeeId,
        CancellationToken ct = default);

    Task EnsureRoutingRuleAllowedAsync(
        Guid fromDepartmentId,
        string? fromRoleCode,
        Guid toDepartmentId,
        string? toRoleCode,
        RoutingMode mode,
        CancellationToken ct = default);

    Task<bool> CanUserAssignInternallyAsync(
        Guid userId,
        Guid departmentId,
        string? roleCode,
        CancellationToken ct = default);

    Task<bool> CanUserViewFullTimelineAsync(
        Guid correspondenceId,
        Guid userId,
        CancellationToken ct = default);

    Task<string?> GetUserDisplayNameAsync(Guid? userId, CancellationToken ct = default);

    Task<IReadOnlyList<Guid>> GetEligibleDepartmentIdsForCallerAsync(
        Guid fromDepartmentId,
        string? fromRoleCode,
        RoutingMode mode,
        CancellationToken ct = default);
}
