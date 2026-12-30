using FluentAssertions;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class OrgSafeguardPolicyTests
{
    [Fact]
    public void DeactivateDepartment_And_Section_Should_Throw_When_Dependencies_Exist()
    {
        var depChild = () => OrgSafeguardPolicy.EnsureCanDeactivateDepartment(1, 0, 0);
        depChild.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-07-DEPT-CHILDREN");

        var depEmp = () => OrgSafeguardPolicy.EnsureCanDeactivateDepartment(0, 2, 0);
        depEmp.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-07-DEPT-EMPLOYEES");

        var depCorr = () => OrgSafeguardPolicy.EnsureCanDeactivateDepartment(0, 0, 3);
        depCorr.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-07-DEPT-CORR");

        var secEmp = () => OrgSafeguardPolicy.EnsureCanDeactivateSection(1, 0);
        secEmp.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-07-SEC-EMPLOYEES");

        OrgSafeguardPolicy.EnsureCanDeactivateDepartment(0, 0, 0);
        OrgSafeguardPolicy.EnsureCanDeactivateSection(0, 0);
    }

    [Fact]
    public void ModifyAdminStatus_Should_Protect_Last_Active_ItSystemAdmin_BR09()
    {
        var user = new User(
            Guid.NewGuid(),
            "admin.sys1",
            "hash",
            [1, 2, 3],
            Guid.NewGuid(),
            RlsScopeLevel.AuthorityWide,
            SecrecyLevel.TopSecret,
            true,
            false,
            true,
            DateTime.UtcNow);

        // Only 0 other IT admins remain -> deactivating or demoting must fail with BR-09
        var deactivateLast = () => OrgSafeguardPolicy.EnsureCanModifyAdminStatus(
            user, RoleCodes.ItSystemAdmin, RoleCodes.ItSystemAdmin, false, true, 0);
        deactivateLast.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-09");

        var demoteLast = () => OrgSafeguardPolicy.EnsureCanModifyAdminStatus(
            user, RoleCodes.ItSystemAdmin, RoleCodes.DepartmentManager, true, false, 0);
        demoteLast.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-09");

        // When at least 1 other active IT admin exists, modifying succeeds
        OrgSafeguardPolicy.EnsureCanModifyAdminStatus(
            user, RoleCodes.ItSystemAdmin, RoleCodes.DepartmentManager, true, false, 1);
    }

    [Fact]
    public void GovernanceChangeRequest_And_Safeguard_Should_Block_MakerChecker_SelfApproval()
    {
        var requester = Guid.NewGuid();
        var req = new GovernanceChangeRequest(
            "CHG-1448-001",
            ChangeRequestType.SystemConfigChange,
            "SystemSetting",
            "Security.LockoutMinutes",
            requester,
            "{\"Value\":\"20\"}",
            "{\"Value\":\"15\"}",
            "تشديد سياسة القفل",
            DateTime.UtcNow);

        var selfApprove = () => req.Approve(requester, "موافق", DateTime.UtcNow);
        selfApprove.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-MAKER-CHECKER");

        var selfReject = () => req.Reject(requester, "مرفوض", DateTime.UtcNow);
        selfReject.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-MAKER-CHECKER");

        var checker = Guid.NewGuid();
        req.Approve(checker, "اعتماد سليم من مسؤول آخر", DateTime.UtcNow);
        req.Status.Should().Be(ChangeRequestStatus.Approved);
        req.ReviewedByUserId.Should().Be(checker);

        // Second approval after terminal state must fail
        var doubleApprove = () => req.Approve(Guid.NewGuid(), "تكرار", DateTime.UtcNow);
        doubleApprove.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-CHANGE-REQ-STATE");
    }

    [Fact]
    public void User_Lockout_And_HijriAdjustmentRule_Should_Enforce_Domain_Bounds()
    {
        var now = DateTime.UtcNow;
        var adminUser = new User(
            Guid.NewGuid(), "audit.officer", "hash", [1, 2], Guid.NewGuid(),
            RlsScopeLevel.AuthorityWide, SecrecyLevel.Secret, false, true, true, now);

        for (var i = 0; i < 5; i++)
        {
            adminUser.RecordFailedLogin(now);
        }

        adminUser.IsLockedOut(now.AddMinutes(5)).Should().BeTrue();
        adminUser.IsLockedOut(now.AddMinutes(16)).Should().BeFalse();

        adminUser.Unlock(now, Guid.NewGuid());
        adminUser.IsLockedOut(now).Should().BeFalse();
        adminUser.FailedLoginAttempts.Should().Be(0);

        var excludeCheck = () => OrgSafeguardPolicy.EnsureUserIsInboxEligible(adminUser);
        excludeCheck.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-EXCLUDE-INBOX");

        var badOffset = () => new HijriAdjustmentRule(1448, 1, 3, "خارج الحد", now, null);
        badOffset.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-HIJRI-OFFSET");
    }
}
