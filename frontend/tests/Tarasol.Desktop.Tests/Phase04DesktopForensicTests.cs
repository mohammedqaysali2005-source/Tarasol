using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase04DesktopForensicTests
{
    private static CurrentUserProfileDto CreateOfficerProfile(string traceCode = "TR-4K8M-7") => new(
        Guid.NewGuid(), Guid.NewGuid(), "officer.test", "موظف اختبار البصمة", "أخصائي",
        Guid.NewGuid(), "الديوان", null, null, "RegistryClerk", "موظف قيد",
        false, 4, 4, false, [1448], ["Inbox.Read", "Archive.Export", "Reports.Export"],
        DateTimeOffset.UtcNow, "1448-07-08", traceCode);

    [Fact]
    public async Task DocumentViewerViewModel_Verifies_OriginalAndDelivered_Sha256_Headers_Correctly()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var corrId = Guid.NewGuid();
        var attId = Guid.NewGuid();

        var originalSample = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }; // PNG signature stub
        var origSha = Convert.ToHexString(SHA256.HashData(originalSample));

        // 1x1 valid PNG bytes for delivered image
        var deliveredPng = CreateTinyValidPng();
        var deliveredSha = Convert.ToHexString(SHA256.HashData(deliveredPng));

        api.GetDlpPolicyAsync(Arg.Any<CancellationToken>())
            .Returns(new DlpWatermarkPolicyDto("TraceCodeOnly", 0.16, "4x6", 4, 6));

        var corrDto = new CorrespondenceListItemDto(
            corrId, "IN-1448-00100", 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "موضوع اختبار",
            CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, DateTime.UtcNow, "1448-07-08",
            null, null, false, null, false, "لا يتطلب رد", false, false,
            Guid.NewGuid(), "الديوان", null, "OnTrack", 3, false, 1);

        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([corrDto], 1, 1, 40, 1, false, false));

        var attDto = new CorrespondenceAttachmentDto(
            attId, "deed.png", "image/png", originalSample.Length, origSha, 1, AttachmentScanMode.DigitalUpload, true, DateTime.UtcNow, 1);
        api.GetCorrespondenceDetailAsync(corrId, Arg.Any<CancellationToken>())
            .Returns(new CorrespondenceDetailDto(
                corrId, "IN-1448-00100", 100, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "موضوع",
                null, null, null, null, null, null, DateTime.UtcNow, "1448-07-08",
                CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, Guid.NewGuid(), "الديوان",
                null, null, null, null, null, null, null, 0, false, null, false, "لا يتطلب رد",
                false, null, false, null, null, null, null, "OnTrack", 3, [], [], [attDto], []));

        api.DownloadStampedAttachmentAsync(attId, "ViewRendered", Arg.Any<CancellationToken>())
            .Returns(new AttachmentDownloadResult(
                deliveredPng,
                "image/png",
                "deed.png",
                origSha,
                deliveredSha,
                "ACC-20261217-9F3A",
                "TR-4K8M-7"));

        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-07-08", 1448);
        session.UpdateProfile(CreateOfficerProfile("TR-4K8M-7"));

        var vm = new DocumentViewerViewModel(api, session);
        await vm.LoadAsync(corrId);

        vm.ErrorMessage.Should().BeNullOrEmpty();
        vm.VerifiedSha256Display.Should().Contain("سلامة الملف: مطابق ✓");
        vm.VerifiedSha256Display.Should().Contain("TR-4K8M-7");
        vm.VerifiedSha256Display.Should().Contain("ACC-20261217-9F3A");
        vm.WatermarkText.Should().Contain("TR-4K8M-7");

        // Tamper scenario: delivered bytes SHA does not match DeliveredSha256 header
        api.DownloadStampedAttachmentAsync(attId, "ViewRendered", Arg.Any<CancellationToken>())
            .Returns(new AttachmentDownloadResult(
                deliveredPng,
                "image/png",
                "deed.png",
                origSha,
                "0000000000000000000000000000000000000000000000000000000000000000",
                "ACC-BAD",
                "TR-4K8M-7"));

        await vm.LoadAsync(corrId);
        vm.ErrorMessage.Should().Contain("بصمة");
    }

    [Fact]
    public void CreateVerifiedZipArchive_Includes_ForensicTraceCode_And_OriginalDeliveredHashes_In_Manifest()
    {
        var bytes = "stamped-file-bytes"u8.ToArray();
        var sha = Convert.ToHexString(SHA256.HashData(bytes));
        var payload = new ZipArchiveEntryPayload(
            "IN-1448-1_doc.pdf",
            bytes,
            sha,
            OriginalSha256: "ORIG1234",
            DeliveredSha256: sha,
            TraceEventCode: "ACC-20261217-AB12");

        var zipBytes = DocumentRenderHelper.CreateVerifiedZipArchive("BOX-01", [payload], "officer.test", "TR-4K8M-7");

        using var ms = new MemoryStream(zipBytes);
        using var arch = new ZipArchive(ms, ZipArchiveMode.Read);
        var manifest = arch.GetEntry("manifest.json");
        manifest.Should().NotBeNull();

        using var reader = new StreamReader(manifest!.Open());
        var json = reader.ReadToEnd();
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("exportedByForensicCode").GetString().Should().Be("TR-4K8M-7");
        var firstFile = doc.RootElement.GetProperty("files")[0];
        firstFile.GetProperty("originalSha256").GetString().Should().Be("ORIG1234");
        firstFile.GetProperty("deliveredSha256").GetString().Should().Be(sha);
        firstFile.GetProperty("traceEventCode").GetString().Should().Be("ACC-20261217-AB12");
    }

    [Fact]
    public void DesktopViews_Contain_AntiCrop_Tiled_VisualBrush_And_CleanOfficial_Checkbox()
    {
        var repoRoot = FindDesktopProjectRoot();
        var docViewerXaml = File.ReadAllText(Path.Combine(repoRoot, "Views", "DocumentViewerView.xaml"));
        docViewerXaml.Should().Contain("TileMode=\"Tile\"");
        docViewerXaml.Should().Contain("Viewport=\"0,0,260,180\"");
        docViewerXaml.Should().Contain("Angle=\"-28\"");

        var reportsXaml = File.ReadAllText(Path.Combine(repoRoot, "Views", "ReportsHubView.xaml"));
        reportsXaml.Should().Contain("TileMode=\"Tile\"");
        reportsXaml.Should().Contain("PreviewWatermarkText");

        var letterXaml = File.ReadAllText(Path.Combine(repoRoot, "Views", "LetterEditorView.xaml"));
        letterXaml.Should().Contain("CleanOfficialDelivery");
    }

    private static byte[] CreateTinyValidPng()
    {
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(4, 4, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
        surface.Canvas.Clear(SkiaSharp.SKColors.White);
        using var img = surface.Snapshot();
        using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string FindDesktopProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Tarasol.Desktop.Wpf");
            if (Directory.Exists(candidate)) return candidate;
            candidate = Path.Combine(dir.FullName, "frontend", "src", "Tarasol.Desktop.Wpf");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not find src/Tarasol.Desktop.Wpf");
    }
}
