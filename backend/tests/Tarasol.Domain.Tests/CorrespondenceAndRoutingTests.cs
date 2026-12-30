using FluentAssertions;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Domain.ValueObjects;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class CorrespondenceAndRoutingTests
{
    private static Correspondence CreateSample(CorrespondenceStatus? targetStatus = null)
    {
        var now = DateTime.UtcNow;
        var corr = new Correspondence(
            "IN-1448-00001",
            1,
            1448,
            CorrespondenceDirection.Inbound,
            "خطاب",
            "خارجي",
            "طلب اعتماد خطة العمل السنوية",
            "ملخص",
            "تنسيق، إداري",
            null,
            "REF-1",
            new DateOnly(2026, 6, 16),
            now,
            "1448-01-01",
            PriorityLevel.Important,
            SecrecyLevel.Public,
            Guid.NewGuid(),
            null,
            null,
            Guid.NewGuid(),
            now.AddDays(3),
            "1448-01-04",
            true);

        if (targetStatus.HasValue && targetStatus.Value != CorrespondenceStatus.Registered)
        {
            corr.TransitionStatus(targetStatus.Value, now.AddMinutes(1), Guid.NewGuid());
        }

        return corr;
    }

    [Fact]
    public void RegistryNumber_Should_Format_And_Parse_All_Directions()
    {
        var inNum = new RegistryNumber(CorrespondenceDirection.Inbound, 1448, 42);
        var outNum = new RegistryNumber(CorrespondenceDirection.Outbound, 1448, 7);
        var memNum = new RegistryNumber(CorrespondenceDirection.Internal, 1448, 123);

        inNum.Value.Should().Be("IN-1448-00042");
        outNum.Value.Should().Be("OUT-1448-00007");
        memNum.Value.Should().Be("MEM-1448-00123");

        RegistryNumber.Parse("mem-1448-00123").Should().Be(memNum);
        RegistryNumber.TryParse("BAD-1448-1", out _).Should().BeFalse();

        var secMemNum = new RegistryNumber(CorrespondenceDirection.Internal, 1448, 123, isSecretScope: true);
        secMemNum.Value.Should().Be("MEM-1448-SEC-00123");
        RegistryNumber.Parse("mem-1448-sec-00123").Should().Be(secMemNum);
        RegistryNumber.TryParse("MEM-1448-XYZ-00123", out _).Should().BeFalse();

        var badSeq = () => new RegistryNumber(CorrespondenceDirection.Inbound, 1448, 0);
        badSeq.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-REG-SEQ");
    }

    [Fact]
    public void StateMachine_Should_Enforce_Valid_Transitions_And_Block_Invalid_Or_Closed()
    {
        var corr = CreateSample();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;

        corr.TransitionStatus(CorrespondenceStatus.UnderStudy, now, actor);
        corr.TransitionStatus(CorrespondenceStatus.Routed, now, actor);
        corr.TransitionStatus(CorrespondenceStatus.Replied, now, actor);
        corr.Settle(Guid.NewGuid(), "تم الرد بكتاب رسمي", now, actor);
        corr.Status.Should().Be(CorrespondenceStatus.Settled);

        corr.TransitionStatus(CorrespondenceStatus.Archived, now, actor);
        corr.TransitionStatus(CorrespondenceStatus.Closed, now, actor);

        var reopenClosed = () => corr.TransitionStatus(CorrespondenceStatus.UnderStudy, now, actor);
        reopenClosed.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-STATE-TERMINAL");

        var invalidJump = () => CorrespondenceStateMachine.EnsureTransitionAllowed(CorrespondenceStatus.Settled, CorrespondenceStatus.Registered);
        invalidJump.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-STATE-TRANSITION");
    }

    [Fact]
    public void RoutingLock_Should_Block_Routing_Until_Unlocked()
    {
        var corr = CreateSample();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;

        corr.LockRouting("مراجعة رئيس الجهة", now, actor);
        corr.IsRoutingLocked.Should().BeTrue();

        var routeAct = () => CorrespondenceStateMachine.EnsureRoutingAllowed(corr);
        routeAct.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-04-LOCKED");

        corr.UnlockRouting(now, actor);
        corr.IsRoutingLocked.Should().BeFalse();
        CorrespondenceStateMachine.EnsureRoutingAllowed(corr);
    }

    [Fact]
    public void ExtendDueDate_Should_Require_Substantive_Reason_BR10()
    {
        var corr = CreateSample();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var emptyAct = () => corr.ExtendOrModifyDueDate(now.AddDays(5), "1448-01-06", "   ", now, actor);
        emptyAct.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-10");

        var shortAct = () => corr.ExtendOrModifyDueDate(now.AddDays(5), "1448-01-06", "تمديد", now, actor);
        shortAct.Should().NotThrow(); // "تمديد" is 5 chars -> test 3 chars below:

        var tooShortAct = () => corr.ExtendOrModifyDueDate(now.AddDays(5), "1448-01-06", "سبب", now, actor);
        tooShortAct.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-10");

        corr.ExtendOrModifyDueDate(now.AddDays(7), "1448-01-08", "طلب مهلة لاستكمال المسح الميداني", now, actor);
        corr.DueDateChangeCount.Should().Be(2);
        corr.DueDateLastChangeReason.Should().Contain("المسح الميداني");
    }

    [Fact]
    public void RoutingBatch_Should_Enforce_Primary_Vs_CcCopy_Rules()
    {
        var corr = CreateSample();
        var depA = Guid.NewGuid();
        var depB = Guid.NewGuid();

        // Non-CC action without primary must fail
        var noPrimary = () => CorrespondenceStateMachine.ValidateRoutingBatch(
            corr,
            [(depA, false, RoutingActionType.Forward)]);
        noPrimary.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-ROUTE-PRIMARY");

        // CC marked as primary must fail
        var ccAsPrimary = () => CorrespondenceStateMachine.ValidateRoutingBatch(
            corr,
            [(depA, true, RoutingActionType.CcCopy)]);
        ccAsPrimary.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-ROUTE-CC");

        // Primary + CC should pass
        CorrespondenceStateMachine.ValidateRoutingBatch(
            corr,
            [(depA, true, RoutingActionType.Forward), (depB, false, RoutingActionType.CcCopy)]);

        // CC routing recipient cannot complete primary step
        var ccStep = new CorrespondenceRouting(corr.Id, 2, Guid.NewGuid(), depA, depB, null, null, false, RoutingActionType.CcCopy, "للعلم", DateTime.UtcNow, "1448-01-02", null);
        var completeCc = () => CorrespondenceStateMachine.EnsureCanCompleteRoutingStep(ccStep);
        completeCc.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-ROUTE-CC-ACTION");
    }

    [Fact]
    public void Settle_Should_Reject_SelfLink_And_Double_Settlement()
    {
        var corr = CreateSample();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var selfSettle = () => corr.Settle(corr.Id, "ربط ذاتي", now, actor);
        selfSettle.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-SELF-LINK");

        corr.Settle(Guid.NewGuid(), "تم التسديد", now, actor);
        var doubleSettle = () => corr.Settle(null, "تكرار", now, actor);
        doubleSettle.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-ALREADY-SETTLED");
    }
}
