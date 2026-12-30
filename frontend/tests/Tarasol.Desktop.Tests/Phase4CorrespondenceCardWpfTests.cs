using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase4CorrespondenceCardWpfTests
{
    private static CurrentUserProfileDto CreateProfile() => new(
        Guid.NewGuid(), Guid.NewGuid(), "clerk", "موظف قيد", "موظف",
        Guid.NewGuid(), "الديوان", null, null, "RegistryClerk", "قيد",
        false, 4, 4, false, [1448],
        ["Inbox.Read", "Correspondence.Create", "Correspondence.Edit", "Routing.Create", "Reports.Export"],
        DateTimeOffset.UtcNow, "1448-07-08");

    [Fact]
    public async Task Card_Hides_PostSave_Buttons_Before_Save_Uses_Null_CustomDue_And_Resets_State()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.UpdateProfile(CreateProfile());
        var deptId = session.CurrentUser!.DepartmentId;

        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([new DepartmentDto(deptId, "D1", "الديوان", null, [])]);
        api.GetEmployeesAsync(null, false, Arg.Any<CancellationToken>()).Returns([]);
        api.GetExternalEntitiesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
        api.GetLookupsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);

        var vm = new CorrespondenceCardViewModel(api, session);
        await vm.InitializeCreateAsync(CorrespondenceDirection.Inbound);

        // Before save: post-save actions & reply hidden, CustomDueWorkdays is null (uses SLA policy!)
        vm.CustomDueWorkdays.Should().BeNull();
        vm.ShowPostSaveActions.Should().BeFalse();
        vm.ShowReplyToInboundButton.Should().BeFalse();
        vm.CanOpenRoutingModal.Should().BeFalse();
        vm.CanSave.Should().BeTrue();
        vm.HasActiveSignatures.Should().BeFalse();

        // Simulate saved Inbound correspondence -> ShowPostSaveActions & ShowReplyToInboundButton appear, CanSave becomes false until edited!
        var corrId = Guid.NewGuid();
        var saved = new CorrespondenceDetailDto(
            corrId, "IN-1448-0001", 1, 1448, CorrespondenceDirection.Inbound, "خطاب", "جهة خارجية", "موضوع اختبار",
            null, null, null, null, null, null, DateTime.UtcNow, "1448-07-08", CorrespondenceStatus.Registered,
            PriorityLevel.Normal, SecrecyLevel.Public, deptId, "الديوان", null, null, null, null,
            null, null, null, 0, false, null, false, "", false, null, false, null, null, null, null, "OnTrack", 3,
            [], [], [], [], null,
            CurrentHolderDepartmentId: deptId, CurrentHolderDepartmentNameAr: "الديوان", CanActAsHolder: true);

        api.CreateCorrespondenceAsync(Arg.Any<CreateCorrespondenceRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(saved);
        api.GetQrPngAsync(corrId, Arg.Any<CancellationToken>()).Returns([]);
        api.GetCorrespondenceSignaturesAsync(corrId, Arg.Any<CancellationToken>()).Returns([]);
        api.GetAllowedNotifyPeersAsync(corrId, Arg.Any<CancellationToken>()).Returns([]);

        vm.Subject = "موضوع اختبار";
        await vm.SaveCommand.ExecuteAsync(null);

        vm.ShowPostSaveActions.Should().BeTrue();
        vm.ShowReplyToInboundButton.Should().BeTrue();
        vm.CanOpenRoutingModal.Should().BeTrue();
        vm.CanSave.Should().BeFalse("after save metadata is immutable and save must be disabled");

        // Editing subject after save keeps CanSave disabled (approved rule: no editing metadata after save)
        vm.Subject = "موضوع معدل";
        vm.CanSave.Should().BeFalse();

        // InitializeCreateAsync for Outbound resets everything (M2-U01)
        await vm.InitializeCreateAsync(CorrespondenceDirection.Outbound, relatedId: corrId, subjectHint: "رد على: موضوع اختبار");
        vm.RelatedCorrespondenceId.Should().Be(corrId);
        vm.ShowPostSaveActions.Should().BeFalse();
        vm.ShowReplyToInboundButton.Should().BeFalse();
        vm.CustomDueWorkdays.Should().BeNull();
        vm.SuccessMessage.Should().BeNull();
    }

    [Fact]
    public async Task CorrespondenceList_ExportExcel_Requests_Correct_Report_Codes_For_Each_Direction()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.UpdateProfile(CreateProfile());

        string? capturedCode = null;
        api.GenerateReportAsync(Arg.Do<string>(c => capturedCode = c), ReportOutputFormat.Excel, Arg.Any<ReportFilterRequestDto?>(), Arg.Any<CancellationToken>())
            .Returns<Task<GeneratedReportFileDto>>(_ => throw new InvalidOperationException("STOP_BEFORE_DIALOG"));

        var vm = new CorrespondenceListViewModel(api, session);

        vm.FixedDirection = CorrespondenceDirection.Inbound;
        await vm.ExportExcelCommand.ExecuteAsync(null);
        capturedCode.Should().Be("RPT-02");

        vm.FixedDirection = CorrespondenceDirection.Outbound;
        await vm.ExportExcelCommand.ExecuteAsync(null);
        capturedCode.Should().Be("RPT-03");

        vm.FixedDirection = CorrespondenceDirection.Internal;
        await vm.ExportExcelCommand.ExecuteAsync(null);
        capturedCode.Should().Be("RPT-04");

        vm.FixedDirection = null;
        await vm.ExportExcelCommand.ExecuteAsync(null);
        capturedCode.Should().Be("RPT-01");
    }
}
