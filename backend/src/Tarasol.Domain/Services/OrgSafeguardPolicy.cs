using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

/// <summary>
/// سياسات الحماية المؤسسية: منع تعطيل وحدة تنظيمية مرتبطة، حماية آخر مسؤول IT (BR-09)، ومنع الاعتماد الذاتي (Maker-Checker).
/// </summary>
public static class OrgSafeguardPolicy
{
    public static void EnsureCanDeactivateDepartment(int activeChildDepartments, int activeEmployees, int openCorrespondences)
    {
        if (activeChildDepartments > 0)
        {
            throw new DomainRuleException("BR-07-DEPT-CHILDREN", "لا يمكن تعطيل إدارة عامة تتبعها إدارات فرعية نشطة.");
        }

        if (activeEmployees > 0)
        {
            throw new DomainRuleException("BR-07-DEPT-EMPLOYEES", "لا يمكن تعطيل إدارة عامة تضم موظفين نشطين؛ يجب نقلهم أولاً.");
        }

        if (openCorrespondences > 0)
        {
            throw new DomainRuleException("BR-07-DEPT-CORR", "لا يمكن تعطيل إدارة عامة لديها معاملات مفتوحة أو قيد المتابعة.");
        }
    }

    public static void EnsureCanDeactivateSection(int activeEmployees, int openCorrespondences)
    {
        if (activeEmployees > 0)
        {
            throw new DomainRuleException("BR-07-SEC-EMPLOYEES", "لا يمكن تعطيل قسم يضم موظفين نشطين.");
        }

        if (openCorrespondences > 0)
        {
            throw new DomainRuleException("BR-07-SEC-CORR", "لا يمكن تعطيل قسم مرتبط بمعاملات مفتوحة.");
        }
    }

    public static void EnsureCanModifyAdminStatus(
        User targetUser,
        string currentRoleCode,
        string newRoleCode,
        bool newIsActive,
        bool newIsAdminAppAllowed,
        int totalOtherActiveItAdminsCount)
    {
        var currentlyAdmin = targetUser.IsActive &&
                             targetUser.IsAdminAppAllowed &&
                             string.Equals(currentRoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);

        if (!currentlyAdmin)
        {
            return;
        }

        var remainsAdmin = newIsActive &&
                           newIsAdminAppAllowed &&
                           string.Equals(newRoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);

        if (!remainsAdmin && totalOtherActiveItAdminsCount < 1)
        {
            throw new DomainRuleException("BR-09", "لا يمكن تعطيل أو سحب صلاحيات آخر مسؤول نظام IT نشط في المنظومة.");
        }
    }

    public static void EnsureMakerCheckerSeparation(Guid requesterUserId, Guid reviewerUserId)
    {
        if (requesterUserId == reviewerUserId)
        {
            throw new DomainRuleException("BR-MAKER-CHECKER", "يُمنع اعتماد أو رفض طلب التغيير ذاتياً بواسطة نفس المسؤول الذي أنشأه.");
        }
    }

    public static void EnsureUserIsInboxEligible(User targetUser)
    {
        if (!targetUser.IsActive || targetUser.IsDeleted)
        {
            throw new DomainRuleException("BR-USER-INACTIVE", "المستخدم المستهدف غير نشط.");
        }

        if (targetUser.ExcludeFromInboxes)
        {
            throw new DomainRuleException("BR-EXCLUDE-INBOX", "هذا الحساب الإداري/الرقابي مستثنى من صناديق التوجيه والمراسلات.");
        }
    }
}
