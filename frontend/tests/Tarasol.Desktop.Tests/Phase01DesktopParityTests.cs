using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase01DesktopParityTests
{
    private static CurrentUserProfileDto CreateProfile(string roleCode, params string[] permissions) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        "test.user",
        "موظف اختبار",
        "رئيس الجهة",
        Guid.NewGuid(),
        "مكتب رئيس الجهة",
        null,
        null,
        roleCode,
        "قيادة عليا",
        false,
        4,
        4,
        false,
        [1448],
        permissions,
        DateTimeOffset.UtcNow,
        "1448-07-08");

    private static AuthLoginResponse CreateLogin(string roleCode, params string[] permissions) => new(
        "jwt-token",
        "refresh-token",
        DateTimeOffset.UtcNow.AddMinutes(15),
        DateTimeOffset.UtcNow.AddHours(8),
        CreateProfile(roleCode, permissions));

    private sealed class CapturingHttpHandler : HttpMessageHandler
    {
        public string? LastRequestUri { get; private set; }
        public string ResponseJson { get; set; } = "{}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri?.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ResponseJson, Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public void H01_H03_DashboardViewModel_And_ApiClient_Should_Use_Fixed_Contracts_And_Roles()
    {
        var session = new SessionContext();
        session.SetLoginSession(CreateLogin("ExecutiveLeadership", "Inbox.Read", "Correspondence.Create"));

        var api = Substitute.For<ITarasolApiClient>();
        var dashVm = new DashboardViewModel(api, session);

        dashVm.CanViewLeadership.Should().BeTrue("ExecutiveLeadership should grant CanViewLeadership even without Reports.Read override");

        var cardVm = new CorrespondenceCardViewModel(api, session);
        cardVm.IsCreateMode = true;
        cardVm.IsEditable.Should().BeTrue("Correspondence.Create must enable correspondence creation");
    }

    [Fact]
    public async Task H03_TarasolApiClient_Should_Send_IsPrimaryDocument_And_BoxCorrespondences_Route()
    {
        var handler = new CapturingHttpHandler
        {
            ResponseJson = """{"id":"11111111-1111-1111-1111-111111111111","originalFileName":"doc.pdf","sha256Hash":"ABC","sizeBytes":4}"""
        };
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var session = new SessionContext();
        var client = new TarasolApiClient(http, session);

        var tempFile = Path.Combine(Path.GetTempPath(), $"p01-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(tempFile, "%PDF-1.4\n%%EOF"u8.ToArray());
        try
        {
            var corrId = Guid.NewGuid();
            await client.UploadAttachmentAsync(corrId, tempFile, AttachmentScanMode.DigitalUpload, pageCount: 2, isPrimary: true);
            handler.LastRequestUri.Should().Contain($"/api/attachments/correspondences/{corrId}");
            handler.LastRequestUri.Should().Contain("isPrimaryDocument=true");

            var boxId = Guid.NewGuid();
            handler.ResponseJson = "[]";
            await client.GetBoxCorrespondencesAsync(boxId);
            handler.LastRequestUri.Should().Be($"/api/archive/boxes/{boxId}/correspondences");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task H03_ArchiveBoxesViewModel_Should_Use_RPT05_And_BoxCorrespondences()
    {
        var session = new SessionContext();
        session.SetLoginSession(CreateLogin("Archivist", "Archive.Read", "Reports.Export"));

        var api = Substitute.For<ITarasolApiClient>();
        string? requestedReportCode = null;
        api.GenerateReportAsync(
                Arg.Do<string>(code => requestedReportCode = code),
                Arg.Any<ReportOutputFormat>(),
                Arg.Any<ReportFilterRequestDto?>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<GeneratedReportFileDto>>(_ => throw new InvalidOperationException("STOP_BEFORE_DIALOG"));

        var box = new ArchiveBoxDto(Guid.NewGuid(), "BOX-01", "صندوق 1", 1448, "A1", 50, 0, 1458, "نشط");
        api.GetBoxCorrespondencesAsync(box.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BoxCorrespondenceDto>>([]));

        var vm = new ArchiveBoxesViewModel(api, session) { SelectedBox = box };

        await vm.PrintBoxIndexCommand.ExecuteAsync(null);
        requestedReportCode.Should().Be("RPT-05");

        await vm.ExportVerifiedZipCommand.ExecuteAsync(null);
        await api.Received(1).GetBoxCorrespondencesAsync(box.Id, Arg.Any<CancellationToken>());
        await api.DidNotReceive().GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void H01_MainShell_Nav_Shows_LetterEditor_For_CorrespondenceCreate()
    {
        WpfTestHost.RunOnSta(() =>
        {
            var api = Substitute.For<ITarasolApiClient>();
            api.GetDashboardSummaryAsync(Arg.Any<short?>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new DashboardSummaryDto(0, 0, 0, 0, 0, 0, 0, 0, 0, 1448, "1448-07-08", DateTimeOffset.UtcNow, [], [])));
            api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new PagedResultDto<CorrespondenceListItemDto>([], 1, 20, 0, 0, false, false)));
            api.GetQueueCountsAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new QueueCountsDto(0, 0, 0, 0, 0, 0)));
            api.GetNotificationsAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationDto>>([]));

            var session = new SessionContext();
            session.SetLoginSession(CreateLogin("RegistryClerk", "Inbox.Read", "Correspondence.Create", "Routing.Read"));
            var realtime = Substitute.For<IRealtimeNotificationService>();

            var dashVm = new DashboardViewModel(api, session);
            var referralsVm = new ReferralsInboxViewModel(api, session);

            var shell = new MainShellViewModel(
                api, session, realtime,
                dashVm,
                new NotificationsViewModel(api, session),
                new CorrespondenceListViewModel(api, session),
                new CorrespondenceCardViewModel(api, session),
                new LetterEditorViewModel(api, session),
                new ProfileViewModel(api, session),
                new ScannerStagingViewModel(api, Substitute.For<IScannerDeviceService>(), session),
                referralsVm,
                new RoutingDispatchViewModel(api, session),
                new DirectoryViewModel(api, session),
                new ArchiveBoxesViewModel(api, session),
                new DocumentViewerViewModel(api, session),
                new ReportsHubViewModel(api, session),
                new BarcodeDeliveryViewModel(api),
                new ExecutiveKpiViewModel(api));

            var method = typeof(MainShellViewModel).GetMethod("BuildNavigationGroups", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            method!.Invoke(shell, null);

            shell.NavigationGroups
                .SelectMany(g => g.Items)
                .Any(i => i.Key == AppScreenKey.LetterEditor)
                .Should().BeTrue("Correspondence.Create must expose LetterEditor in navigation sidebar");

            dashVm.GoToUnreadQueueCommand.Execute(null);
            referralsVm.ActiveQueue.Should().Be("AssignedToMe");
            referralsVm.UnreadOnly.Should().BeTrue();
        });
    }
}
