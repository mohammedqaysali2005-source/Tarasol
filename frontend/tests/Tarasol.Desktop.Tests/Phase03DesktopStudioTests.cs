using FluentAssertions;
using NSubstitute;
using SkiaSharp;
using System.IO;
using System.Windows;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase03DesktopStudioTests
{
    private static AuthorityBrandingDto SampleBranding => new(
        "منظومة الإدارة الإلكترونية",
        "هيئة الاختبار المؤسسية للوثائق",
        "هيئة الاختبار",
        "الإدارة العامة للديوان",
        "الرقم: {{RegistryNumber}}\nالتاريخ: {{HijriDate}}\nالموافق: {{GregorianDate}}",
        "المنطقة الشرقية — المقر الرئيسي",
        "info@tarasol.local",
        "{{AuthorityShortName}} | {{Username}}",
        "#1D4ED8",
        "#1E3A8A",
        "#D97706",
        true,
        true,
        false,
        "image/png",
        "etag-test",
        "/api/directory/branding/logo");

    [Fact]
    public async Task BrandingService_Applies_Dynamic_Title_And_Header_To_Login_Shell_And_LetterEditor()
    {
        var api = Substitute.For<ITarasolApiClient>();
        api.CheckHealthAsync(Arg.Any<CancellationToken>()).Returns(true);
        api.GetBrandingAsync(Arg.Any<CancellationToken>()).Returns(SampleBranding);

        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-05-12", 1448);

        var branding = new BrandingService(api);
        await branding.RefreshAsync();

        var loginVm = new LoginViewModel(api, session, branding);
        await loginVm.InitializeAsync();
        loginVm.BrandingHeadline.Should().Contain("هيئة الاختبار المؤسسية للوثائق");

        var letterVm = new LetterEditorViewModel(api, session, branding);
        letterVm.BrandingSubtitleAr.Should().Contain("هيئة الاختبار المؤسسية للوثائق");
        letterVm.CustomRightHeader.Should().Contain("هيئة الاختبار المؤسسية للوثائق");
        letterVm.PreviewRightLine1.Should().Be("منظومة الإدارة الإلكترونية");
        letterVm.PreviewRightLine2.Should().Be("هيئة الاختبار المؤسسية للوثائق");
    }

    [Fact]
    public async Task LetterEditor_Supports_Standalone_Draft_Template_Interpolation_And_Attachment_Upload()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-06-01", 1448);

        var tpl = new LetterTemplateDto(
            Guid.NewGuid(),
            "TPL-EXEC",
            "خطاب توجيه إداري",
            "صادر",
            "الأخ / {{RecipientTitle}}، نهديكم التحية بخصوص {{Subject}} ({0}).",
            "مدير عام الديوان",
            null,
            "المدير العام — ختم الديوان",
            ShowBarcodeByDefault: false,
            RequiresOfficialSeal: true);

        api.GetBrandingAsync(Arg.Any<CancellationToken>()).Returns(SampleBranding);
        api.GetLetterTemplatesAsync(Arg.Any<CancellationToken>()).Returns([tpl]);
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([], 0, 1, 25, 1, false, false));

        var branding = new BrandingService(api);
        var vm = new LetterEditorViewModel(api, session, branding);
        await vm.LoadAsync();

        vm.Templates.Should().ContainSingle();
        vm.SelectedTemplate.Should().Be(tpl);
        vm.ShowQrAndBarcode.Should().BeFalse();
        vm.SignatureFooter.Should().Be("المدير العام — ختم الديوان");
        vm.LetterBody.Should().Contain(vm.RecipientLine);

        ReportFilterRequestDto? capturedFilter = null;
        var samplePdf = CreateTwoPageSamplePdf();
        api.GenerateReportAsync("RPT-24", ReportOutputFormat.Pdf, Arg.Do<ReportFilterRequestDto>(f => capturedFilter = f), Arg.Any<CancellationToken>())
            .Returns(new GeneratedReportFileDto(samplePdf, "application/pdf", "RPT-24.pdf"));

        // Verify standalone filter request without any linked correspondence
        vm.LinkedCorrespondence.Should().BeNull();
        vm.RecipientLine = "سعادة المحافظ المحترم";
        vm.LetterSubject = "اعتماد الخطة السنوية";
        var standaloneFilter = vm.BuildFilterRequest();
        standaloneFilter.CorrespondenceId.Should().BeNull();
        standaloneFilter.RecipientTitleAr.Should().Be("سعادة المحافظ المحترم");
        standaloneFilter.LetterSubjectAr.Should().Be("اعتماد الخطة السنوية");
        standaloneFilter.CustomRightHeader.Should().Contain("هيئة الاختبار المؤسسية للوثائق");

        // Link correspondence and verify SaveAsAttachmentCommand uploads generated RPT-24 PDF as primary attachment
        var corrId = Guid.NewGuid();
        var item = new CorrespondenceListItemDto(
            corrId, "OUT-1448-00010", 1448, CorrespondenceDirection.Outbound, "خطاب", "داخلي",
            "موضوع مرتبط", CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public,
            DateTime.UtcNow, "1448-06-01", null, null, false, null, false, "بانتظار الرد", false, false,
            Guid.NewGuid(), "الشؤون الإدارية", "الجهة الخارجية (أ)", "OnTrack", 5, true, 0);

        vm.LinkedCorrespondence = item;
        api.UploadAttachmentAsync(corrId, Arg.Any<string>(), AttachmentScanMode.DigitalUpload, 2, true, Arg.Any<CancellationToken>())
            .Returns(new AttachmentUploadResponseDto(Guid.NewGuid(), "letter.pdf", "abcd1234", 2048));

        await vm.SaveAsAttachmentCommand.ExecuteAsync(null);

        await api.Received(1).UploadAttachmentAsync(
            corrId,
            Arg.Is<string>(p => p.EndsWith(".pdf")),
            AttachmentScanMode.DigitalUpload,
            2,
            true,
            Arg.Any<CancellationToken>());
        capturedFilter.Should().NotBeNull();
        capturedFilter!.RecipientTitleAr.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ReportsHub_Supports_Multipage_Pagination_And_Zoom_And_Dashboard_Uses_Real_ActivitySeries()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-06-01", 1448);
        session.UpdateProfile(new CurrentUserProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "emp", "الموظف", "موظف", Guid.NewGuid(), "الإدارة", null, null,
            "Employee", "موظف", false, 1, 1, false,
            [1448], ["Reports.Read", "Reports.Export", "Inbox.Read"],
            DateTimeOffset.UtcNow, "1448-06-01"));

        var rpt = new ReportDefinitionDto(
            Guid.NewGuid(), "RPT-01", "التقارير اليومية", "سجل القيد", "وصف",
            "Reports.Read", true, true, true, false, 1, true,
            "Landscape", true, "تقرير مخصّص");

        api.GetReportDefinitionsAsync(Arg.Any<CancellationToken>()).Returns([rpt]);
        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([]);

        var twoPagePdf = CreateTwoPageSamplePdf();
        api.GenerateReportAsync("RPT-01", ReportOutputFormat.Pdf, Arg.Any<ReportFilterRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(new GeneratedReportFileDto(twoPagePdf, "application/pdf", "RPT-01.pdf"));

        var reportsVm = new ReportsHubViewModel(api, session);
        await reportsVm.LoadAsync();
        WpfTestHost.RunOnSta(() =>
        {
            reportsVm.PreviewPdfCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        });

        reportsVm.TotalPages.Should().Be(2);
        reportsVm.CurrentPage.Should().Be(1);
        reportsVm.NextPageCommand.Execute(null);
        reportsVm.CurrentPage.Should().Be(2);
        reportsVm.PageCounterDisplay.Should().Be("الصفحة 2 من 2");
        reportsVm.PrevPageCommand.Execute(null);
        reportsVm.CurrentPage.Should().Be(1);

        reportsVm.ZoomInCommand.Execute(null);
        reportsVm.ZoomScale.Should().BeGreaterThan(1.0);
        reportsVm.ResetZoomCommand.Execute(null);
        reportsVm.ZoomScale.Should().Be(1.0);

        // Verify DashboardViewModel queries GetActivitySeriesAsync & OpenDrilldownCommand filters by bucket FromUtc/ToUtc
        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);
        api.GetDashboardSummaryAsync(null, Arg.Any<CancellationToken>()).Returns(new DashboardSummaryDto(
            5, 2, 2, 1, 0, 0, 0, 1, 0, 1448, "1448-06-01", DateTimeOffset.UtcNow, [], []));
        api.GetQueueCountsAsync(Arg.Any<CancellationToken>()).Returns(new QueueCountsDto(0, 0, 0, 0, 0, 0));
        api.GetActivitySeriesAsync("6M", Arg.Any<CancellationToken>()).Returns(new ActivitySeriesResponseDto(
            "6M", 1448, [new ActivitySeriesPointDto("2026/12", 2, 2, 1, 5, from, to, null)]));
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([], 0, 1, 25, 1, false, false));

        var dashVm = new DashboardViewModel(api, session);
        await dashVm.LoadAsync();
        dashVm.ChartPeriodLabels.Should().ContainSingle("2026/12");

        await dashVm.OpenDrilldownCommand.ExecuteAsync("2026/12");
        await api.Received().GetCorrespondencesAsync(
            Arg.Is<CorrespondenceQueryFilter>(f => f.FromUtc == from && f.ToUtc == to),
            Arg.Any<CancellationToken>());
    }

    private static byte[] CreateTwoPageSamplePdf()
    {
        var img1 = Path.Combine(Path.GetTempPath(), $"p3-1-{Guid.NewGuid():N}.png");
        var img2 = Path.Combine(Path.GetTempPath(), $"p3-2-{Guid.NewGuid():N}.png");
        try
        {
            WriteSamplePng(img1, SKColors.DarkGreen);
            WriteSamplePng(img2, SKColors.DarkGoldenrod);
            var scanner = new WiaScannerService();
            var pdfPath = scanner.MergeImagesToSinglePdfAsync([img1, img2]).GetAwaiter().GetResult();
            var bytes = File.ReadAllBytes(pdfPath);
            if (File.Exists(pdfPath)) File.Delete(pdfPath);
            return bytes;
        }
        finally
        {
            if (File.Exists(img1)) File.Delete(img1);
            if (File.Exists(img2)) File.Delete(img2);
        }
    }

    private static void WriteSamplePng(string path, SKColor color)
    {
        using var bmp = new SKBitmap(100, 80);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(color);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 90);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }
}
