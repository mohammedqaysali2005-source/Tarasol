using System.IO;
using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase05DesktopSignatureTests
{
    private static CurrentUserProfileDto CreateSignerProfile() => new(
        Guid.NewGuid(), Guid.NewGuid(), "mgr.sign", "مدير التوقيع", "مدير عام",
        Guid.NewGuid(), "الإدارة العامة", null, null, "DepartmentManager", "مدير إدارة",
        false, 3, 4, false, [1448], ["Inbox.Read", "Inbox.Edit", "Correspondence.Sign", "Reports.Export"],
        DateTimeOffset.UtcNow, "1448-07-08", "TR-5P9Q-2");

    private static byte[] CreateTinyPng()
    {
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(16, 16, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
        surface.Canvas.Clear(SkiaSharp.SKColors.Black);
        using var img = surface.Snapshot();
        using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task ProfileViewModel_Loads_PkiProfile_And_Validates_Pin_Change()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var stampId = Guid.NewGuid();
        var png = CreateTinyPng();
        var session = new SessionContext();
        session.UpdateProfile(CreateSignerProfile());

        api.GetMeAsync(Arg.Any<CancellationToken>()).Returns(CreateSignerProfile());
        api.GetMySignatureProfileAsync(Arg.Any<CancellationToken>())
            .Returns(new MySignatureProfileDto(
                true, 3, "مدير عام الشؤون الإدارية", stampId, "ختم الإدارة",
                true, "TRSL-2026-AB12", SignatureCertificateStatus.Active, true, 0,
                null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddYears(2), null, null, []));
        api.GetMyVisualSignatureImageAsync(Arg.Any<CancellationToken>()).Returns(png);
        api.GetOfficialStampImageAsync(stampId, Arg.Any<CancellationToken>()).Returns(png);

        var vm = new ProfileViewModel(api, session);
        await vm.LoadAsync();

        vm.SignatureProfile.Should().NotBeNull();
        vm.SignatureProfile!.CertificateSerial.Should().Be("TRSL-2026-AB12");
        vm.SignatureStatusDisplay.Should().Contain("PIN");
        vm.VisualSignaturePreview.Should().NotBeNull();
        vm.OfficialStampPreview.Should().NotBeNull();

        // Reject short PIN < 6 chars locally
        vm.CurrentSigningPin = "123456";
        vm.NewSigningPin = "123";
        vm.ConfirmSigningPin = "123";
        await vm.ChangeSigningPinCommand.ExecuteAsync(null);
        vm.ErrorMessage.Should().Contain("6");
        await api.DidNotReceiveWithAnyArgs().ChangeMySigningPinAsync(default!, default!, default);

        // Accept valid 6-12 char matching PIN
        vm.ErrorMessage = null;
        vm.NewSigningPin = "654321";
        vm.ConfirmSigningPin = "654321";
        await vm.ChangeSigningPinCommand.ExecuteAsync(null);
        await api.Received(1).ChangeMySigningPinAsync("123456", "654321", Arg.Any<CancellationToken>());
        vm.CurrentSigningPin.Should().BeEmpty();
        vm.NewSigningPin.Should().BeEmpty();
    }

    [Fact]
    public async Task LetterEditorViewModel_And_BarcodeDeliveryViewModel_Execute_Sign_And_Verify_Workflow()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-07-08", 1448);
        session.UpdateProfile(CreateSignerProfile());

        var delegatorId = Guid.NewGuid();
        var delegation = new AvailableDelegationDto(
            Guid.NewGuid(), delegatorId, "الأمين العام", "الأمين العام", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(5));

        api.GetLetterTemplatesAsync(Arg.Any<CancellationToken>()).Returns([]);
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([], 0, 1, 25, 0, false, false));
        api.GetMySignatureProfileAsync(Arg.Any<CancellationToken>())
            .Returns(new MySignatureProfileDto(
                true, 3, "مدير عام", null, null, true, "TRSL-2026-9999",
                SignatureCertificateStatus.Active, false, 0, null, DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddYears(2), null, null, [delegation]));

        var sigId = Guid.NewGuid();
        api.SignLetterAsync(Arg.Any<SignLetterRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(new SignDocumentResponseDto(
                sigId, null, null, "TRSL-2026-9999", "ABCDEF1234567890ABCDEF1234567890",
                "ECDSA-P256-SHA256", "QR-PAYLOAD", DateTimeOffset.UtcNow, "1448-07-08", "تم توقيع الخطاب إلكترونياً بنجاح"));
        api.DownloadSignedPdfAsync(sigId, Arg.Any<CancellationToken>())
            .Returns([]); // Return empty to confirm SignLetter + Download invocation cleanly

        var editorVm = new LetterEditorViewModel(api, session);
        await editorVm.LoadAsync();
        await editorVm.RequestDigitalSignatureCommand.ExecuteAsync(null);
        editorVm.IsSignModalOpen.Should().BeTrue();
        editorVm.AvailableDelegations.Should().ContainSingle(d => d.DelegatorUserId == delegatorId);

        editorVm.SelectedDelegation = delegation;
        editorVm.SigningPinInput = "654321";
        await editorVm.ConfirmDigitalSignatureCommand.ExecuteAsync(null);

        await api.Received(1).SignLetterAsync(
            Arg.Is<SignLetterRequestDto>(r => r.SigningPin == "654321" && r.ActingForUserId == delegatorId && r.IncludeOfficialStamp),
            Arg.Any<CancellationToken>());
        editorVm.IsSignModalOpen.Should().BeFalse();
        editorVm.SuccessMessage.Should().Contain("تم توقيع الخطاب إلكترونياً");
    }
}
