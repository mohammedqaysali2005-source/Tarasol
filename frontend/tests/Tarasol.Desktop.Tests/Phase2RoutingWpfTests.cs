using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase2RoutingWpfTests
{
    private sealed class TestViewModel : ViewModelBase
    {
        public Task<bool> InvokeSafeAsync(Func<Task> action, string success) => RunSafeAsync(action, success);
    }

    [Fact]
    public async Task RoutingModal_Locks_Correspondence_Without_Picker_Disables_Primary_On_Cc_And_Rejects_OutOfRange_Workdays()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var deptId = Guid.NewGuid();
        var corrId = Guid.NewGuid();

        api.GetDepartmentsAsync(Arg.Any<CancellationToken>())
            .Returns([new DepartmentDto(deptId, "D1", "الشؤون الإدارية", null, [])]);
        api.GetEmployeesAsync(null, true, Arg.Any<CancellationToken>())
            .Returns([]);

        var vm = new RoutingDispatchViewModel(api, session);
        await vm.OpenForCorrespondenceAsync(corrId, "1448/1/00010", "معاملة اختبار", false, null);

        vm.TargetCorrespondenceId.Should().Be(corrId);
        vm.TargetHeaderDisplay.Should().Be("1448/1/00010 — معاملة اختبار");
        await api.DidNotReceive().GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>());

        // CcCopy unchecks & disables primary
        vm.SelectedTargetIsPrimary = true;
        vm.SelectedActionType = RoutingActionType.CcCopy;
        vm.SelectedTargetIsPrimary.Should().BeFalse();
        vm.IsPrimaryCheckboxEnabled.Should().BeFalse();

        // Out-of-range StepWorkdays (99) shows error instead of clamping silently to 60
        vm.SelectedTreeNode = new OrgTreeNode(deptId, "الشؤون الإدارية", "إدارة", deptId, null, null, []);
        vm.StepWorkdays = 99;
        vm.CalculatedDueDisplay.Should().Contain("60");
        vm.AddSelectedTreeNodeToBatchCommand.Execute(null);
        vm.ErrorMessage.Should().Contain("60");
        vm.StagedTargets.Should().BeEmpty();

        // Duplicate target prevention in batch
        vm.StepWorkdays = 3;
        vm.SelectedActionType = RoutingActionType.Forward;
        vm.SelectedTargetIsPrimary = true;
        vm.AddSelectedTreeNodeToBatchCommand.Execute(null);
        vm.StagedTargets.Should().HaveCount(1);
        vm.AddSelectedTreeNodeToBatchCommand.Execute(null);
        vm.StagedTargets.Should().HaveCount(1);
        vm.ErrorMessage.Should().Contain("مسبقاً");
    }

    [Fact]
    public async Task ViewModelBase_RunSafeAsync_Suppresses_SuccessMessage_When_ErrorMessage_Is_Set()
    {
        var vm = new TestViewModel();
        var ok = await vm.InvokeSafeAsync(() =>
        {
            vm.ErrorMessage = "حدث خطأ منطقي";
            return Task.CompletedTask;
        }, "نجاح كاذب لا يجب أن يظهر");

        ok.Should().BeFalse();
        vm.ErrorMessage.Should().Be("حدث خطأ منطقي");
        vm.SuccessMessage.Should().BeNull();
    }

    [Fact]
    public void ClientPolicyHelper_EstimateDueWorkdays_Shifts_Weekend_Start_To_Saturday()
    {
        // Thursday 2026-12-24 -> shifts to Saturday 2026-12-26 -> +1 workday = Sunday 2026-12-27
        var fromThursday = ClientPolicyHelper.EstimateDueWorkdays(new DateTime(2026, 12, 24), 1);
        fromThursday.Should().Be(new DateTime(2026, 12, 27));

        // Friday 2026-12-25 -> shifts to Saturday 2026-12-26 -> +1 workday = Sunday 2026-12-27
        var fromFriday = ClientPolicyHelper.EstimateDueWorkdays(new DateTime(2026, 12, 25), 1);
        fromFriday.Should().Be(new DateTime(2026, 12, 27));

        // Wednesday 2026-12-23 -> +1 workday skips Thu/Fri = Saturday 2026-12-26
        var fromWednesday = ClientPolicyHelper.EstimateDueWorkdays(new DateTime(2026, 12, 23), 1);
        fromWednesday.Should().Be(new DateTime(2026, 12, 26));
    }

    [Fact]
    public void ReferralsInbox_ShowReceiveCompleteActions_Only_In_Actionable_Queues()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var vm = new ReferralsInboxViewModel(api, session);

        vm.ActiveQueue = "AssignedToMe";
        vm.ShowReceiveCompleteActions.Should().BeTrue();
        vm.ActiveQueue = "AwaitingMyReply";
        vm.ShowReceiveCompleteActions.Should().BeTrue();
        vm.ActiveQueue = "AssignedByMe";
        vm.ShowReceiveCompleteActions.Should().BeFalse();
        vm.ActiveQueue = "AwaitingOthers";
        vm.ShowReceiveCompleteActions.Should().BeFalse();
    }
}
