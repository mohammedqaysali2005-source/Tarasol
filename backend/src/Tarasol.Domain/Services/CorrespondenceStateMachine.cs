using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

/// <summary>
/// آلة حالات المراسلة (8 حالات) وقواعد الانتقال والإقفال والإحالة الأساسية مقابل النسخ للعلم (CC).
/// </summary>
public static class CorrespondenceStateMachine
{
    private static readonly IReadOnlyDictionary<CorrespondenceStatus, HashSet<CorrespondenceStatus>> AllowedTransitions =
        new Dictionary<CorrespondenceStatus, HashSet<CorrespondenceStatus>>
        {
            [CorrespondenceStatus.Registered] =
            [
                CorrespondenceStatus.UnderStudy,
                CorrespondenceStatus.Routed,
                CorrespondenceStatus.Delivered,
                CorrespondenceStatus.Settled,
                CorrespondenceStatus.Archived
            ],
            [CorrespondenceStatus.UnderStudy] =
            [
                CorrespondenceStatus.Routed,
                CorrespondenceStatus.Replied,
                CorrespondenceStatus.Delivered,
                CorrespondenceStatus.Settled,
                CorrespondenceStatus.Archived
            ],
            [CorrespondenceStatus.Routed] =
            [
                CorrespondenceStatus.UnderStudy,
                CorrespondenceStatus.Replied,
                CorrespondenceStatus.Delivered,
                CorrespondenceStatus.Settled,
                CorrespondenceStatus.Archived
            ],
            [CorrespondenceStatus.Replied] =
            [
                CorrespondenceStatus.Routed,
                CorrespondenceStatus.Delivered,
                CorrespondenceStatus.Settled,
                CorrespondenceStatus.Archived
            ],
            [CorrespondenceStatus.Delivered] =
            [
                CorrespondenceStatus.Replied,
                CorrespondenceStatus.Settled,
                CorrespondenceStatus.Archived
            ],
            [CorrespondenceStatus.Settled] =
            [
                CorrespondenceStatus.Archived,
                CorrespondenceStatus.Closed
            ],
            [CorrespondenceStatus.Archived] =
            [
                CorrespondenceStatus.Closed
            ],
            [CorrespondenceStatus.Closed] = []
        };

    public static bool CanTransition(CorrespondenceStatus from, CorrespondenceStatus to)
        => from == to || (AllowedTransitions.TryGetValue(from, out var next) && next.Contains(to));

    public static void EnsureTransitionAllowed(CorrespondenceStatus from, CorrespondenceStatus to)
    {
        if (from == to)
        {
            return;
        }

        if (from == CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-STATE-TERMINAL", "المعاملة مغلقة نهائياً ولا يمكن تغيير حالتها.");
        }

        if (!CanTransition(from, to))
        {
            throw new DomainRuleException("BR-STATE-TRANSITION", $"لا يمكن الانتقال من الحالة ({from}) إلى ({to}).");
        }
    }

    public static void EnsureRoutingAllowed(Correspondence correspondence)
    {
        if (correspondence.IsDeleted)
        {
            throw new DomainRuleException("BR-DELETED", "لا يمكن إحالة معاملة محذوفة.");
        }

        if (correspondence.IsRoutingLocked)
        {
            throw new DomainRuleException("BR-04-LOCKED", $"المعاملة مقفلة حالياً عن الإحالة: {correspondence.LockReason}");
        }

        if (correspondence.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-STATE-LOCKED", "لا يمكن إحالة معاملة مؤرشفة أو مغلقة.");
        }

        if (correspondence.WaitingBatchGroupId.HasValue)
        {
            var waitMsg = correspondence.WaitingMode switch
            {
                RoutingMode.SharedNeedsReply => "المعاملة بانتظار اكتمال ردود الجهات المحال إليها ولا يمكن التصرف عليها الآن.",
                RoutingMode.SharedForInfo => "أُحيلت المعاملة للاطلاع وبانتظار أرشفة جميع الجهات لنسخها.",
                RoutingMode.InternalAssignment => "المعاملة مكلَّف بها موظف داخل الجهة وبانتظار رده.",
                _ => "المعاملة قيد الانتظار حالياً ولا يمكن التصرف عليها."
            };
            throw new DomainRuleException("BR-ROUTE-WAITING", waitMsg);
        }
    }

    public static void ValidateRoutingBatch(
        Correspondence correspondence,
        IReadOnlyCollection<(Guid ToDepartmentId, bool IsPrimary, RoutingActionType ActionType)> targets)
    {
        EnsureRoutingAllowed(correspondence);

        if (targets.Count == 0)
        {
            throw new DomainRuleException("BR-ROUTE-EMPTY", "يجب تحديد جهة مستلمة واحدة على الأقل للإحالة.");
        }

        var hasActionTarget = targets.Any(t => t.IsPrimary && t.ActionType != RoutingActionType.CcCopy);
        var hasNonCcTarget = targets.Any(t => t.ActionType != RoutingActionType.CcCopy);

        if (hasNonCcTarget && !hasActionTarget)
        {
            throw new DomainRuleException("BR-ROUTE-PRIMARY", "تتطلب الإحالة تحديد جهة واحدة على الأقل كإحالة أصلية (وليست نسخة للعلم فقط).");
        }

        if (targets.Any(t => t.IsPrimary && t.ActionType == RoutingActionType.CcCopy))
        {
            throw new DomainRuleException("BR-ROUTE-CC", "النسخة للعلم (CC) لا يمكن أن تحمل صفة الإحالة الأصلية التنفيذية.");
        }
    }

    public static void EnsureCanCompleteRoutingStep(CorrespondenceRouting routing)
    {
        if (!routing.IsPrimary || routing.ActionType == RoutingActionType.CcCopy)
        {
            throw new DomainRuleException("BR-ROUTE-CC-ACTION", "مستلم النسخة للعلم (CC) يحق له الاطلاع والتعليق فقط ولا يغلق مسار الإحالة التنفيذية.");
        }
    }
}
