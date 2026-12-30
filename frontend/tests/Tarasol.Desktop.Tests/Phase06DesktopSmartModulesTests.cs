using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase06DesktopSmartModulesTests
{
    private static CurrentUserProfileDto CreateProfile() => new(
        Guid.NewGuid(), Guid.NewGuid(), "mgr.test", "مدير الاختبار", "مدير",
        Guid.NewGuid(), "الإدارة العامة", null, null, "DepartmentManager", "مدير إدارة",
        false, 3, 4, false, [1448],
        ["Inbox.Read", "Correspondence.Read", "Correspondence.Create", "Correspondence.Edit", "Archive.Create", "Archive.Edit"],
        DateTimeOffset.UtcNow, "1448-07-08", "TR-6K8M-9");

    [Fact]
    public void AppConfiguration_Respects_EnvVar_Then_GpoRegistry_Then_AppSettings_Priority()
    {
        var envWinner = AppConfiguration.Resolve(
            _ => "https://env.tarasol.local/",
            () => "https://gpo.tarasol.local",
            () => """{"ApiBaseUrl":"https://file.tarasol.local"}""");
        envWinner.ApiBaseUrl.Should().Be("https://env.tarasol.local");

        var gpoWinner = AppConfiguration.Resolve(
            _ => null,
            () => "https://gpo.tarasol.local/",
            () => """{"ApiBaseUrl":"https://file.tarasol.local"}""");
        gpoWinner.ApiBaseUrl.Should().Be("https://gpo.tarasol.local");

        var fileWinner = AppConfiguration.Resolve(
            _ => null,
            () => null,
            () => """{"ApiBaseUrl":"https://file.tarasol.local/"}""");
        fileWinner.ApiBaseUrl.Should().Be("https://file.tarasol.local");

        var fallback = AppConfiguration.Resolve(_ => null, () => null, () => null);
        fallback.ApiBaseUrl.Should().Be(AppConfiguration.DefaultApiBaseUrl);
    }

    [Fact]
    public async Task CorrespondenceCardViewModel_Loads_ScopedPeers_Sends_PeerNotification_And_MultiRecipients()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.SyncServerClock(DateTimeOffset.UtcNow, "1448-07-08", 1448);
        session.UpdateProfile(CreateProfile());

        var deptId = Guid.NewGuid();
        var ext1 = new ExternalEntityDto(Guid.NewGuid(), "E1", "الجهة الخارجية (ب)", "مؤسسة", null, null, null, null, true);
        var ext2 = new ExternalEntityDto(Guid.NewGuid(), "E2", "الجهة الخارجية (أ)", "مؤسسة", null, null, null, null, true);
        var peerId = Guid.NewGuid();

        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([new DepartmentDto(deptId, "D1", "الديوان", null, [])]);
        api.GetEmployeesAsync(Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);
        api.GetExternalEntitiesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([ext1, ext2]);
        api.GetLookupsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
        api.GetStagingBatchesAsync(Arg.Any<CancellationToken>()).Returns([]);
        api.GetQrPngAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        api.GetAllowedNotifyPeersAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns([new AllowedNotifyPeerDto(peerId, "مدير الإدارة", "الإدارة التجريبية", "مُحيل المعاملة الأصلي")]);

        var createdId = Guid.NewGuid();
        var detail = new CorrespondenceDetailDto(
            createdId, "OUT-1448-00010", 10, 1448, CorrespondenceDirection.Outbound, "خطاب", "جهة خارجية",
            "موضوع متعدد الجهات", null, null, ext1.Id, ext1.NameAr, null, null, DateTime.UtcNow, "1448-07-08",
            CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, deptId, "الديوان",
            null, null, null, null, null, null, null, 0, false, null, false, "بانتظار الرد", false, null, false, null,
            null, null, null, "OnTrack", 3, [], [], [], [],
            [
                new CorrespondenceRecipientDto(Guid.NewGuid(), ext1.Id, ext1.NameAr, RecipientRole.PrimaryOriginal, false, null, null, null),
                new CorrespondenceRecipientDto(Guid.NewGuid(), ext2.Id, ext2.NameAr, RecipientRole.CcCopy, false, null, null, null)
            ]);

        api.CreateCorrespondenceAsync(Arg.Any<CreateCorrespondenceRequestDto>(), Arg.Any<CancellationToken>()).Returns(detail);
        api.GetCorrespondenceDetailAsync(createdId, Arg.Any<CancellationToken>()).Returns(detail);
        api.SendScopedPeerNotificationAsync(createdId, Arg.Any<SendScopedPeerNotificationRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(new ScopedNotificationResultDto(Guid.NewGuid(), Guid.NewGuid(), peerId, "مدير الإدارة", DateTimeOffset.UtcNow, "تم إرسال الإشعار المقيّد بنجاح"));

        var vm = new CorrespondenceCardViewModel(api, session);
        await vm.InitializeCreateAsync(CorrespondenceDirection.Outbound);
        vm.Subject = "موضوع متعدد الجهات";
        vm.SelectedExternalEntityId = ext1.Id;
        vm.SelectedCcEntityToAdd = ext2;
        vm.AddCcRecipientCommand.Execute(null);
        vm.CcRecipients.Should().ContainSingle(e => e.Id == ext2.Id);

        await vm.SaveCommand.ExecuteAsync(null);
        await api.Received(1).CreateCorrespondenceAsync(
            Arg.Is<CreateCorrespondenceRequestDto>(r => r.Recipients != null && r.Recipients.Count == 2),
            Arg.Any<CancellationToken>());

        vm.AllowedNotifyPeers.Should().ContainSingle(p => p.UserId == peerId);
        vm.SelectedNotifyPeer = vm.AllowedNotifyPeers[0];
        vm.ScopedNotificationText = "تمت المتابعة";
        await vm.SendScopedNotificationCommand.ExecuteAsync(null);

        await api.Received(1).SendScopedPeerNotificationAsync(
            createdId,
            Arg.Is<SendScopedPeerNotificationRequestDto>(x => x.TargetUserId == peerId && x.MessageAr == "تمت المتابعة"),
            Arg.Any<CancellationToken>());
        vm.SuccessMessage.Should().Contain("تم إرسال الإشعار المقيّد");
    }

    [Fact]
    public async Task ArchiveBoxesViewModel_Assigns_Thematic_Folder_With_Physical_Box()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        session.UpdateProfile(CreateProfile());

        var box = new ArchiveBoxDto(Guid.NewGuid(), "BOX-01", "صندوق 1", 1448, "رف أ", 50, 0, 1458, "نشط");
        var folder = new ArchiveFolderDto(Guid.NewGuid(), null, "FLD-01", "مجلد القضايا", null, null, 10, 0);
        var corr = new CorrespondenceListItemDto(
            Guid.NewGuid(), "IN-1448-1", 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "موضوع",
            CorrespondenceStatus.Registered, PriorityLevel.Normal, SecrecyLevel.Public, DateTime.UtcNow, "1448-07-08",
            null, null, false, null, false, "لا يتطلب رد", false, false, Guid.NewGuid(), "الديوان", null, "OnTrack", 2, false, 0);

        api.GetArchiveBoxesAsync(Arg.Any<short?>(), Arg.Any<CancellationToken>()).Returns([box]);
        api.GetArchiveFoldersAsync(Arg.Any<CancellationToken>()).Returns([folder]);
        api.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns([]);
        api.GetCorrespondencesAsync(Arg.Any<CorrespondenceQueryFilter>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultDto<CorrespondenceListItemDto>([corr], 1, 1, 35, 1, false, false));

        var vm = new ArchiveBoxesViewModel(api, session);
        await vm.LoadAsync();

        vm.Folders.Should().ContainSingle(f => f.Id == folder.Id);
        vm.SelectedFolder = folder;
        vm.AssignFileCode = "F-100";
        await vm.AssignCorrespondenceCommand.ExecuteAsync(null);

        await api.Received(1).AssignArchiveAsync(
            Arg.Is<AssignArchiveRequestDto>(r => r.ArchiveBoxId == box.Id && r.ArchiveFolderId == folder.Id && r.FileCode == "F-100"),
            Arg.Any<CancellationToken>());
    }
}
