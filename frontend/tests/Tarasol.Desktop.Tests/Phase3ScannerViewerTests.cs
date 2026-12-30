using System.IO;
using FluentAssertions;
using NSubstitute;
using SkiaSharp;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase3ScannerViewerTests
{
    private static byte[] MakePngBytes(SKColor color)
    {
        using var bmp = new SKBitmap(32, 32);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(color);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    [Fact]
    public async Task ScannerModal_Merges_MultiPage_To_Single_Pdf_And_Cleans_Up_Temp_Files()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var scanner = Substitute.For<IScannerDeviceService>();
        var session = new SessionContext();

        var p1 = Path.Combine(Path.GetTempPath(), $"p3s1-{Guid.NewGuid():N}.png");
        var p2 = Path.Combine(Path.GetTempPath(), $"p3s2-{Guid.NewGuid():N}.png");
        var merged = Path.Combine(Path.GetTempPath(), $"p3m-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(p1, MakePngBytes(SKColors.Green));
        await File.WriteAllBytesAsync(p2, MakePngBytes(SKColors.Gold));
        await File.WriteAllBytesAsync(merged, "%PDF-1.4\n%%EOF"u8.ToArray());

        try
        {
            scanner.DiscoverDevices().Returns([new ScannerDeviceInfo("DEV1", "ماسح اختبار", "Test", true)]);
            scanner.AcquireFromWiaAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns([p1, p2]);
            scanner.MergeImagesToSinglePdfAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
                .Returns(merged);
            api.UploadAttachmentAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<AttachmentScanMode>(), Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(new AttachmentUploadResponseDto(Guid.NewGuid(), "merged.pdf", "ABC", 100));

            var vm = new ScannerStagingViewModel(api, scanner, session);
            var corrId = Guid.NewGuid();
            Guid? savedFor = null;
            vm.PagesSaved += (_, id) => savedFor = id;

            await vm.OpenForCorrespondenceAsync(corrId, "1448/1/00007");
            vm.TargetCorrespondenceId.Should().Be(corrId);
            vm.SelectedScanMode.Should().Be(AttachmentScanMode.MultiPage);

            // Load pages & verify MultiPage merges into ONE PDF (M4-B01)
            scanner.NormalizeInputFilesToImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns([p1, p2]);
            await vm.LoadLocalFilesIntoWorkspaceAsync([p1, p2]);
            vm.ScannedPages.Should().HaveCount(2);

            await vm.AttachDirectlyToCorrespondenceAsync();
            await scanner.Received(1).MergeImagesToSinglePdfAsync(Arg.Is<IReadOnlyList<string>>(l => l.Count == 2), Arg.Any<CancellationToken>());
            await api.Received(1).UploadAttachmentAsync(corrId, merged, AttachmentScanMode.MultiPage, 2, true, Arg.Any<CancellationToken>());
            scanner.Received().CleanupTempFiles(Arg.Any<IEnumerable<string>>());
            savedFor.Should().Be(corrId);
            vm.ScannedPages.Should().BeEmpty();
        }
        finally
        {
            foreach (var f in new[] { p1, p2, merged }) if (File.Exists(f)) File.Delete(f);
        }
    }

    [Fact]
    public async Task DocumentViewer_Clears_Rendered_Image_On_Sha_Mismatch_And_Requests_DownloadStamped()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var corrId = Guid.NewGuid();
        var attId = Guid.NewGuid();
        var validBytes = MakePngBytes(SKColors.DarkGreen);
        var validSha = DocumentRenderHelper.ComputeSha256Hex(validBytes);

        var corr = new CorrespondenceListItemDto(
            corrId, "1448/1/00099", 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "فحص",
            CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, DateTime.UtcNow, "1448-07-08",
            null, null, false, null, false, "", false, false, Guid.NewGuid(), "الإدارة", null, "OnTrack", 3, false, 1);

        var att = new CorrespondenceAttachmentDto(attId, "test.png", "image/png", validBytes.Length, validSha, 1, AttachmentScanMode.DigitalUpload, true, DateTime.UtcNow, 1, false);
        var detail = new CorrespondenceDetailDto(
            corrId, "1448/1/00099", 99, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "فحص", null, null,
            null, null, null, null, DateTime.UtcNow, "1448-07-08", CorrespondenceStatus.Registered,
            PriorityLevel.Normal, SecrecyLevel.Public, Guid.NewGuid(), "الإدارة", null, null, null, null,
            null, null, null, 0, false, null, false, "", false, null, false, null, null, null, null, "OnTrack", 3,
            [], [], [att], [], null);

        api.GetDlpPolicyAsync(Arg.Any<CancellationToken>()).Returns(new DlpWatermarkPolicyDto("TraceCodeOnly", 0.14, "4x6", 4, 6));
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([corr], 1, 100, 1, 1, false, false));
        api.GetCorrespondenceDetailAsync(corrId, Arg.Any<CancellationToken>()).Returns(detail);

        // Return BAD delivered SHA -> must clear RenderedPageImage (M4-B10)
        api.DownloadStampedAttachmentAsync(attId, "ViewRendered", Arg.Any<CancellationToken>())
            .Returns(new AttachmentDownloadResult(validBytes, "image/png", "test.png", validSha, "0000BADSHA", "EVT-1", "TR-2345-2"));

        var vm = new DocumentViewerViewModel(api, session);
        await vm.LoadAsync(corrId);

        vm.RenderedPageImage.Should().BeNull();
        vm.ErrorMessage.Should().Contain("SHA-256");

        // Now verify ArchiveBoxesViewModel leaves SelectedFolder NULL by default (M4-B08)
        var box = new ArchiveBoxDto(Guid.NewGuid(), "BOX-1", "صندوق", 1448, "A1", 10, 0, 1458, "نشط");
        var folder = new ArchiveFolderDto(Guid.NewGuid(), null, "F1", "مجلد", null, null, 10, 0);
        api.GetArchiveBoxesAsync(Arg.Any<short?>(), Arg.Any<CancellationToken>()).Returns([box]);
        api.GetArchiveFoldersAsync(Arg.Any<CancellationToken>()).Returns([folder]);
        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([]);
        var archVm = new ArchiveBoxesViewModel(api, session);
        await archVm.LoadAsync();
        archVm.SelectedFolder.Should().BeNull();
    }
}
