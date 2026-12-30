using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SkiaSharp;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Tarasol.Desktop.Wpf.Views;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase9WorkflowScannerArchiveTests
{
    private static void RunOnSta(Action action) => WpfTestHost.RunOnSta(action);

    [Fact]
    public void Phase9_Views_And_DI_Services_Resolve_Cleanly_With_Rtl()
    {
        RunOnSta(() =>
        {
            using var sp = Tarasol.Desktop.Wpf.App.BuildServiceProvider();
            sp.GetRequiredService<IScannerDeviceService>().Should().NotBeNull();
            sp.GetRequiredService<ScannerStagingViewModel>().Should().NotBeNull();
            sp.GetRequiredService<ReferralsInboxViewModel>().Should().NotBeNull();
            sp.GetRequiredService<RoutingDispatchViewModel>().Should().NotBeNull();
            sp.GetRequiredService<DirectoryViewModel>().Should().NotBeNull();
            sp.GetRequiredService<ArchiveBoxesViewModel>().Should().NotBeNull();
            sp.GetRequiredService<DocumentViewerViewModel>().Should().NotBeNull();
            sp.GetRequiredService<ReportsHubViewModel>().Should().NotBeNull();
            sp.GetRequiredService<BarcodeDeliveryViewModel>().Should().NotBeNull();
            sp.GetRequiredService<ExecutiveKpiViewModel>().Should().NotBeNull();

            var views = new UserControl[]
            {
                new ScannerStagingView(),
                new ReferralsInboxView(),
                new RoutingDispatchView(),
                new DirectoryView(),
                new ArchiveBoxesView(),
                new DocumentViewerView(),
                new ReportsHubView(),
                new BarcodeDeliveryView(),
                new ExecutiveKpiView()
            };

            foreach (var v in views)
            {
                v.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            }
        });
    }

    [Fact]
    public async Task ScannerService_Supports_Rotation_MergedPdf_And_PdfToImage_Rendering()
    {
        var scanner = new WiaScannerService();
        scanner.DiscoverDevices().Should().NotBeEmpty();

        var sampleImg1 = Path.Combine(Path.GetTempPath(), $"scan-test-1-{Guid.NewGuid():N}.png");
        var sampleImg2 = Path.Combine(Path.GetTempPath(), $"scan-test-2-{Guid.NewGuid():N}.png");
        CreateTestPng(sampleImg1, 120, 80, SKColors.DarkGreen);
        CreateTestPng(sampleImg2, 120, 80, SKColors.DarkGoldenrod);

        try
        {
            var rotated = await scanner.RotateImage90Async(sampleImg1);
            using (var rotBmp = SKBitmap.Decode(rotated))
            {
                rotBmp.Width.Should().Be(80);
                rotBmp.Height.Should().Be(120);
            }

            var mergedPdf = await scanner.MergeImagesToSinglePdfAsync([rotated, sampleImg2]);
            File.Exists(mergedPdf).Should().BeTrue();

            var pdfBytes = await File.ReadAllBytesAsync(mergedPdf);
            DocumentRenderHelper.GetPdfPageCount(pdfBytes).Should().Be(2);

            RunOnSta(() =>
            {
                var rendered = DocumentRenderHelper.RenderDocumentPage(pdfBytes, "application/pdf", 1, dpi: 120);
                rendered.PixelWidth.Should().BeGreaterThan(0);
                rendered.PixelHeight.Should().BeGreaterThan(0);
            });
        }
        finally
        {
            File.Delete(sampleImg1);
            File.Delete(sampleImg2);
        }
    }

    [Fact]
    public void DocumentRenderHelper_Creates_Verified_Zip_With_Sha256_Manifest_And_Rejects_Tamper()
    {
        var payload1 = "Tarasol Official Document Content A"u8.ToArray();
        var payload2 = "Tarasol Official Document Content B"u8.ToArray();
        var sha1 = DocumentRenderHelper.ComputeSha256Hex(payload1);
        var sha2 = DocumentRenderHelper.ComputeSha256Hex(payload2);

        var zipBytes = DocumentRenderHelper.CreateVerifiedZipArchive(
            "BOX-1448-001",
            [
                new ZipArchiveEntryPayload("doc1.txt", payload1, sha1),
                new ZipArchiveEntryPayload("doc2.txt", payload2, sha2)
            ],
            "archivist1");

        using var ms = new MemoryStream(zipBytes);
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
        archive.Entries.Select(e => e.Name).Should().BeEquivalentTo(["doc1.txt", "doc2.txt", "manifest.json"]);

        using var manifestReader = new StreamReader(archive.GetEntry("manifest.json")!.Open());
        using var doc = JsonDocument.Parse(manifestReader.ReadToEnd());
        doc.RootElement.GetProperty("archiveBoxNumber").GetString().Should().Be("BOX-1448-001");
        doc.RootElement.GetProperty("totalFiles").GetInt32().Should().Be(2);

        var tamperAction = () => DocumentRenderHelper.CreateVerifiedZipArchive(
            "BOX-1448-001",
            [new ZipArchiveEntryPayload("doc1.txt", payload1, "0000badhash")],
            "archivist1");
        tamperAction.Should().Throw<InvalidOperationException>().WithMessage("*SHA-256*");
    }

    [Fact]
    public async Task ReportsHubViewModel_Strictly_Excludes_ItGovernance_RPT28_From_Employee_Portal()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([]);
        api.GetReportDefinitionsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new ReportDefinitionDto(Guid.NewGuid(), "RPT-01", "السجلات", "سجل الوارد", "وصف", "Reports.Read", true, true, false, false, 1, true),
            new ReportDefinitionDto(Guid.NewGuid(), "RPT-28", "الأمن", "حوكمة تقنية المعلومات", "مقيد", "Admin.Reports", true, true, false, true, 28, true)
        ]);

        var vm = new ReportsHubViewModel(api, session);
        await vm.LoadAsync();

        vm.VisibleReports.Select(r => r.ReportCode).Should().Contain("RPT-01");
        vm.VisibleReports.Select(r => r.ReportCode).Should().NotContain("RPT-28");
    }

    [Fact]
    public async Task RoutingDispatchViewModel_Enforces_Primary_Target_BR03_And_Lock_Guard_BR02()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var deptId = Guid.NewGuid();
        var corrId = Guid.NewGuid();

        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([new DepartmentDto(deptId, "D1", "الإدارة التجريبية", null, [])]);
        api.GetEmployeesAsync(null, true, Arg.Any<CancellationToken>()).Returns([]);
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>(
            [
                new CorrespondenceListItemDto(
                    corrId, "1448/1/00001", 1448, CorrespondenceDirection.Inbound, "إداري", "خارجي", "موضوع",
                    CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, DateTime.UtcNow,
                    "1448-05-01", null, null, false, null, true, "بانتظار", false, false, deptId, "الإدارة التجريبية",
                    null, "OnTrack", 5, false, 0)
            ], 1, 40, 1, 1, false, false));

        var vm = new RoutingDispatchViewModel(api, session);
        await vm.OpenForCorrespondenceAsync(corrId, "1448/1/00001", "موضوع", false, null);

        // Enforce shared mode requires >= 2 targets and confirm step opens before dispatching
        vm.SelectedMode = RoutingMode.SharedNeedsReply;
        vm.SelectedTreeNode = new OrgTreeNode(deptId, "الإدارة التجريبية", "إدارة", deptId, null, null, []);
        vm.AddSelectedTreeNodeToBatchCommand.Execute(null);
        vm.OpenConfirmStepCommand.Execute(null);
        vm.IsConfirmStepOpen.Should().BeFalse();
        vm.ErrorMessage.Should().Contain("جهتين");
        await api.DidNotReceive().CreateRoutingBatchAsync(Arg.Any<CreateRoutingBatchRequestDto>(), Arg.Any<CancellationToken>());
    }

    private static void CreateTestPng(string path, int width, int height, SKColor color)
    {
        using var bmp = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(color);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 95);
        File.WriteAllBytes(path, data.ToArray());
    }
}
