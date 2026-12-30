using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

/// <summary>
/// Pure domain policy enforcing single-holder custody, referral modes, and admin-configured routing rules.
/// </summary>
public static class RoutingWorkflowPolicy
{
    public static void ValidateBatchShape(Correspondence correspondence, RoutingMode mode, int targetCount)
    {
        CorrespondenceStateMachine.EnsureRoutingAllowed(correspondence);

        if (targetCount <= 0)
        {
            throw new DomainRuleException("BR-ROUTE-EMPTY", "يجب تحديد جهة مستلمة واحدة على الأقل للإحالة.");
        }

        switch (mode)
        {
            case RoutingMode.ExclusiveTransfer:
                if (targetCount != 1)
                {
                    throw new DomainRuleException("BR-ROUTE-EXCLUSIVE-ONE", "الإحالة غير المشتركة تقبل جهة واحدة فقط.");
                }
                break;

            case RoutingMode.SharedNeedsReply:
            case RoutingMode.SharedForInfo:
                if (targetCount < 2)
                {
                    throw new DomainRuleException("BR-ROUTE-SHARED-MIN2", "الإحالة المشتركة تتطلب اختيار جهتين أو أكثر معاً.");
                }
                break;

            case RoutingMode.InternalAssignment:
                if (targetCount != 1)
                {
                    throw new DomainRuleException("BR-ROUTE-INTERNAL-ONE", "التكليف الداخلي يُوجَّه لموظف واحد داخل الجهة.");
                }
                break;

            default:
                throw new DomainRuleException("BR-ROUTE-MODE-INVALID", "نوع الإحالة غير صالح.");
        }
    }

    public static bool IsModeAllowedByRule(RoutingRule rule, RoutingMode mode) => mode switch
    {
        RoutingMode.ExclusiveTransfer => rule.AllowExclusive,
        RoutingMode.SharedNeedsReply => rule.AllowSharedNeedsReply,
        RoutingMode.SharedForInfo => rule.AllowSharedForInfo,
        RoutingMode.InternalAssignment => rule.AllowInternalAssignment,
        _ => true
    };

    /// <summary>
    /// Evaluates admin routing rules:
    /// Default = ALLOWED when no rule applies to the source.
    /// Explicit Deny (IsAllowed = false) always blocks.
    /// If one or more Allow rules target the source (department/role), the destination & mode must match at least one Allow rule.
    /// </summary>
    public static bool EvaluateRoutingAllowed(
        IReadOnlyCollection<RoutingRule> activeRules,
        Guid fromDepartmentId,
        string? fromRoleCode,
        Guid toDepartmentId,
        string? toRoleCode,
        RoutingMode mode)
    {
        if (activeRules.Count == 0)
        {
            return true;
        }

        static bool MatchesEndpoint(Guid? ruleDeptId, string? ruleRole, Guid actualDeptId, string? actualRole)
        {
            var deptMatches = !ruleDeptId.HasValue || ruleDeptId.Value == actualDeptId;
            var roleMatches = string.IsNullOrWhiteSpace(ruleRole) ||
                              string.Equals(ruleRole, actualRole, StringComparison.OrdinalIgnoreCase);
            return deptMatches && roleMatches;
        }

        // 1. Explicit deny rules always take precedence
        foreach (var rule in activeRules.Where(r => r.IsActive && !r.IsAllowed))
        {
            if (MatchesEndpoint(rule.FromDepartmentId, rule.FromRoleCode, fromDepartmentId, fromRoleCode) &&
                MatchesEndpoint(rule.ToDepartmentId, rule.ToRoleCode, toDepartmentId, toRoleCode) &&
                IsModeAllowedByRule(rule, mode))
            {
                return false;
            }
        }

        // 2. If any allow-list rules exist specifically for this source, enforce them
        var sourceAllowRules = activeRules
            .Where(r => r.IsActive && r.IsAllowed &&
                        (r.FromDepartmentId.HasValue || !string.IsNullOrWhiteSpace(r.FromRoleCode)) &&
                        MatchesEndpoint(r.FromDepartmentId, r.FromRoleCode, fromDepartmentId, fromRoleCode))
            .ToList();

        if (sourceAllowRules.Count == 0)
        {
            return true;
        }

        return sourceAllowRules.Any(r =>
            MatchesEndpoint(r.ToDepartmentId, r.ToRoleCode, toDepartmentId, toRoleCode) &&
            IsModeAllowedByRule(r, mode));
    }

    public static string GetRoutingModeLabelAr(RoutingMode mode) => mode switch
    {
        RoutingMode.ExclusiveTransfer => "إحالة غير مشتركة",
        RoutingMode.SharedNeedsReply => "مشتركة تحتاج رداً",
        RoutingMode.SharedForInfo => "مشتركة للاطلاع",
        RoutingMode.ReturnToSender => "إرجاع إلى المُحيل",
        RoutingMode.InternalAssignment => "تكليف داخلي",
        _ => "إحالة"
    };
}
