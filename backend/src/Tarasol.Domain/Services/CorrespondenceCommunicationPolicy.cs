using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

public sealed record ScopedRoutingHop(
    Guid RoutingId,
    int SequenceOrder,
    Guid FromUserId,
    Guid FromDepartmentId,
    Guid ToDepartmentId,
    Guid? ToEmployeeId);

public sealed record AllowedCommunicationPeer(
    Guid UserId,
    string RelationLabelAr);

/// <summary>
/// Pure domain policy enforcing BR-COMM-SCOPE:
/// Direct notifications and manager-to-manager communication within a correspondence
/// are strictly restricted to direct/initial assignors and direct assignees of that item.
/// </summary>
public static class CorrespondenceCommunicationPolicy
{
    public static IReadOnlyList<AllowedCommunicationPeer> ComputeAllowedPeerIds(
        Guid currentUserId,
        Guid? currentEmployeeId,
        Guid? currentDepartmentId,
        bool isCurrentDeptManager,
        Guid registeredByUserId,
        IReadOnlyList<ScopedRoutingHop> routings,
        IReadOnlyDictionary<Guid, Guid> employeeToUserMap,
        IReadOnlyDictionary<Guid, Guid> departmentManagerUserMap,
        ISet<Guid> eligibleUserIds)
    {
        var peers = new Dictionary<Guid, string>();

        void TryAdd(Guid? uid, string label)
        {
            if (!uid.HasValue || uid.Value == Guid.Empty || uid.Value == currentUserId) return;
            if (!eligibleUserIds.Contains(uid.Value)) return;
            peers.TryAdd(uid.Value, label);
        }

        var ordered = routings.OrderBy(r => r.SequenceOrder).ToList();
        var first = ordered.FirstOrDefault();

        foreach (var r in ordered)
        {
            var isRecipient =
                (currentEmployeeId.HasValue && r.ToEmployeeId == currentEmployeeId.Value) ||
                (isCurrentDeptManager && currentDepartmentId.HasValue && r.ToDepartmentId == currentDepartmentId.Value);

            var isSender =
                r.FromUserId == currentUserId ||
                (isCurrentDeptManager && currentDepartmentId.HasValue && r.FromDepartmentId == currentDepartmentId.Value);

            if (isRecipient)
            {
                TryAdd(r.FromUserId, "مُحيل الإحالة الحالية");
                if (departmentManagerUserMap.TryGetValue(r.FromDepartmentId, out var fromMgr))
                {
                    TryAdd(fromMgr, "مدير الإدارة المُحيلة");
                }
                if (first is not null)
                {
                    TryAdd(first.FromUserId, "مُحيل المعاملة الأصلي");
                }
                TryAdd(registeredByUserId, "منشئ / مسجل المعاملة");
            }

            if (isSender)
            {
                if (r.ToEmployeeId.HasValue && employeeToUserMap.TryGetValue(r.ToEmployeeId.Value, out var toUid))
                {
                    TryAdd(toUid, "المُحال إليه المباشر");
                }
                if (departmentManagerUserMap.TryGetValue(r.ToDepartmentId, out var toMgr))
                {
                    TryAdd(toMgr, "مدير الإدارة المُحال إليها");
                }
            }
        }

        return peers.Select(kv => new AllowedCommunicationPeer(kv.Key, kv.Value)).ToList();
    }

    public static void EnsurePeerAllowed(Guid targetUserId, IReadOnlyCollection<Guid> allowedPeerUserIds)
    {
        if (!allowedPeerUserIds.Contains(targetUserId))
        {
            throw new DomainRuleException(
                "BR-COMM-SCOPE",
                "التواصل والإشعارات في هذه المعاملة محصور بمن أحالك أو من أحلتهم فقط.");
        }
    }
}
