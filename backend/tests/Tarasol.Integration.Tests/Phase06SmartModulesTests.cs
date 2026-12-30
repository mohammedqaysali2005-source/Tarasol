using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Common.Models;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Workers;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class Phase06WebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string ConnStr = IntegrationTestDatabase.CreateConnectionString("Phase06");

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP06Vault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP06Staging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTesting");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnStr);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Phase06_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Security:QrHmacSecret", "Tarasol_Phase06_Qr_Hmac_Secret_Key_2026");
        builder.UseSetting("Vault:RootPath", VaultRoot);
        builder.UseSetting("Vault:StagingRootPath", StagingRoot);
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(VaultRoot);
        Directory.CreateDirectory(StagingRoot);
        await DropDbAsync();
        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: false);
    }

    public new async Task DisposeAsync()
    {
        await DropDbAsync();
        if (Directory.Exists(VaultRoot)) Directory.Delete(VaultRoot, true);
        if (Directory.Exists(StagingRoot)) Directory.Delete(StagingRoot, true);
        await base.DisposeAsync();
    }

    private static async Task DropDbAsync()
    {
        await IntegrationTestDatabase.DropDatabaseAsync(ConnStr);
    }
}

public sealed class Phase06SmartModulesTests : IClassFixture<Phase06WebAppFactory>
{
    private readonly Phase06WebAppFactory _factory;

    public Phase06SmartModulesTests(Phase06WebAppFactory factory)
    {
        _factory = factory;
    }

    private sealed record IdCodeResp(Guid Id, string Code);
    private sealed record IdNameResp(Guid Id, string NameAr);
    private sealed record CreatedUserResp(Guid Id, Guid EmployeeId, string Username);
    private sealed record ArchiveBoxDtoResp(Guid Id, string BoxNumber);
    private sealed record ArchiveFolderDtoResp(Guid Id, string Code, string NameAr);
    private sealed record BoxCorrDtoResp(Guid CorrespondenceId, string RegistryNumber, string? ArchiveFolderNameAr);

    [Fact]
    public async Task EndToEnd_ScopedManagerNotifications_LiveDelegationTransfer_MultiRecipients_And_ThematicFolders_Should_Pass()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var deniedMutationGrants = await db.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS [Value]
                FROM sys.database_permissions
                WHERE grantee_principal_id = DATABASE_PRINCIPAL_ID(N'TarasolAppUser')
                  AND state = 'D'
                  AND permission_name IN (N'UPDATE', N'DELETE')
                  AND (
                      (class = 1 AND major_id = OBJECT_ID(N'[core].[DigitalSignatures]'))
                      OR (class = 3 AND major_id = SCHEMA_ID(N'audit'))
                  )
                """).SingleAsync();
            deniedMutationGrants.Should().BeGreaterThanOrEqualTo(4);

            var immutableTrigger = await db.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS [Value]
                FROM sys.triggers
                WHERE name = N'TR_AttachmentAccessLogs_Immutable'
                  AND is_disabled = 0
                """).SingleAsync();
            immutableTrigger.Should().Be(1);
        }

        var adminClient = _factory.CreateClient();
        var mgrAClient = _factory.CreateClient();
        var mgrBClient = _factory.CreateClient();
        var mgrCClient = _factory.CreateClient();
        var delegateDClient = _factory.CreateClient();

        // 1. Setup clean authority
        var initResp = await adminClient.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "الجهة التجريبية للاختبار",
            authorityShortNameAr = "تراسل-06",
            countryAr = "منظومة الإدارة الإلكترونية",
            departmentCode = "DEP-A",
            departmentNameAr = "الإدارة التجريبية",
            adminFullNameAr = "مسؤول النظام",
            adminEmployeeNumber = "ADM-P06-01",
            adminUsername = "admin_p06",
            adminPassword = "AdminP06#Pass2026!",
            installStarterTemplates = true
        });
        initResp.StatusCode.Should().Be(HttpStatusCode.OK, await initResp.Content.ReadAsStringAsync());
        await LoginAsync(adminClient, "admin_p06", "AdminP06#Pass2026!", "AdminWeb");

        var depts = await adminClient.GetFromJsonAsync<List<IdNameResp>>("/api/admin/governance/departments");
        var deptAId = depts!.First().Id;

        var deptBResp = await adminClient.PostAsJsonAsync("/api/admin/governance/departments", new { code = "DEP-B", nameAr = "إدارة التخطيط", displayOrder = 2 });
        deptBResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var deptBId = (await deptBResp.Content.ReadFromJsonAsync<IdNameResp>())!.Id;

        var deptCResp = await adminClient.PostAsJsonAsync("/api/admin/governance/departments", new { code = "DEP-C", nameAr = "إدارة التخطيط", displayOrder = 3 });
        deptCResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var deptCId = (await deptCResp.Content.ReadFromJsonAsync<IdNameResp>())!.Id;

        // Create role with Inbox, Correspondence (incl. Sign), Routing, Archive
        var allPerms = await adminClient.GetFromJsonAsync<List<IdCodeResp>>("/api/admin/roles/permissions");
        var permCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Inbox.Read", "Correspondence.Read", "Correspondence.Create", "Correspondence.Edit", "Correspondence.Sign",
            "Routing.Create", "Routing.Edit", "Archive.Read", "Archive.Create", "Archive.Edit", "Directory.Read", "Directory.Create",
            "Reports.Read", "Reports.Export"
        };
        var roleResp = await adminClient.PostAsJsonAsync("/api/admin/roles", new
        {
            code = "SmartManagerRole",
            nameAr = "مدير مختص",
            descriptionAr = "اختبار المرحلة 06",
            defaultRlsScopeLevel = 2,
            defaultMaxClearance = 4,
            isAdminAppRole = false,
            permissionIds = allPerms!.Where(p => permCodes.Contains(p.Code)).Select(p => p.Id).ToArray()
        });
        roleResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var roleId = (await roleResp.Content.ReadFromJsonAsync<IdCodeResp>())!.Id;

        var mgrA = await CreateUserAsync(adminClient, deptAId, roleId, "MGR-A", "مدير أ (الإدارة)", "mgr_a", "MgrAPass#2026!", signingEnabled: true, pin: "111222");
        var mgrB = await CreateUserAsync(adminClient, deptBId, roleId, "MGR-B", "مدير ب (التخطيط)", "mgr_b", "MgrBPass#2026!", signingEnabled: true, pin: "222333");
        var mgrC = await CreateUserAsync(adminClient, deptCId, roleId, "MGR-C", "مدير ج (التخطيط)", "mgr_c", "MgrCPass#2026!", signingEnabled: false, pin: null);
        var delD = await CreateUserAsync(adminClient, deptCId, roleId, "DEL-D", "المفوض د", "delegate_d", "DelDPass#2026!", signingEnabled: true, pin: "333444");

        // Login and set permanent passwords (+ PIN for signing users)
        await LoginAndChangeAppPasswordAsync(mgrAClient, "mgr_a", "MgrAPass#2026!", "MgrAStrong#99!");
        await LoginAndChangeAppPasswordAsync(mgrBClient, "mgr_b", "MgrBPass#2026!", "MgrBStrong#99!");
        await LoginAndChangeAppPasswordAsync(mgrCClient, "mgr_c", "MgrCPass#2026!", "MgrCStrong#99!");
        await LoginAndChangeAppPasswordAsync(delegateDClient, "delegate_d", "DelDPass#2026!", "DelDStrong#99!");

        (await delegateDClient.PostAsJsonAsync("/api/signatures/me/change-pin", new { currentPin = "333444", newPin = "777888" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 2. Create 3 External Entities + Outbound correspondence to 1 Primary + 2 CcCopy recipients
        var ext1 = await CreateExtAsync(adminClient, "EXT-01", "الجهة الخارجية (ب)");
        var ext2 = await CreateExtAsync(adminClient, "EXT-02", "الجهة الخارجية (أ)");
        var ext3 = await CreateExtAsync(adminClient, "EXT-03", "الجهاز المركزي للرقابة");

        var corrResp = await mgrAClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "خطاب", "جهة خارجية", "تعميم مشترك لثلاث جهات",
            "اختبار تعدد مستلمي الصادر والتواصل المقيّد", null, ext1, null, null,
            PriorityLevel.Important, SecrecyLevel.Public, deptAId, null, mgrA.EmployeeId, 4, true,
            null,
            new[]
            {
                new CorrespondenceRecipientInput(ext1, RecipientRole.PrimaryOriginal),
                new CorrespondenceRecipientInput(ext2, RecipientRole.CcCopy),
                new CorrespondenceRecipientInput(ext3, RecipientRole.CcCopy)
            }));
        corrResp.StatusCode.Should().Be(HttpStatusCode.Created, await corrResp.Content.ReadAsStringAsync());
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        corr.Recipients.Should().HaveCount(3);

        // Mark 1 recipient copy delivered
        var ccRec = corr.Recipients!.First(r => r.RecipientRole == RecipientRole.CcCopy);
        (await mgrAClient.PostAsJsonAsync($"/api/correspondences/{corr.Id}/recipients/{ccRec.Id}/deliver", new { recipientName = "مندوب الجهة", receiptCode = "REC-22" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Manager A routes to Manager B -> Test BR-COMM-SCOPE
        var routeResp = await mgrAClient.PostAsJsonAsync("/api/routings/batch", new
        {
            correspondenceId = corr.Id,
            targets = new[]
            {
                new
                {
                    toDepartmentId = deptBId,
                    toSectionId = (Guid?)null,
                    toEmployeeId = (Guid?)mgrB.EmployeeId,
                    isPrimary = true,
                    actionType = RoutingActionType.Forward,
                    instructionText = "يرجى المراجعة والإفادة",
                    stepWorkdays = 3
                }
            }
        });
        routeResp.StatusCode.Should().Be(HttpStatusCode.OK, await routeResp.Content.ReadAsStringAsync());

        // Manager B queries allowed-notify-peers -> contains Manager A, NOT Manager C
        var peersB = await mgrBClient.GetFromJsonAsync<List<AllowedNotifyPeerDto>>($"/api/correspondences/{corr.Id}/allowed-notify-peers");
        peersB.Should().NotBeNull();
        peersB!.Select(p => p.UserId).Should().Contain(mgrA.Id);
        peersB!.Select(p => p.UserId).Should().NotContain(mgrC.Id);

        // Manager B notifies Manager A -> 200 OK + NotificationItem + Outbox ReplyPosted
        var notifyOk = await mgrBClient.PostAsJsonAsync($"/api/correspondences/{corr.Id}/notify-peer", new
        {
            targetUserId = mgrA.Id,
            messageAr = "تم الاستلام وجاري العمل"
        });
        notifyOk.StatusCode.Should().Be(HttpStatusCode.OK, await notifyOk.Content.ReadAsStringAsync());

        // Manager B tries notifying unrelated Manager C -> 422 BR-COMM-SCOPE
        var notifyBlocked = await mgrBClient.PostAsJsonAsync($"/api/correspondences/{corr.Id}/notify-peer", new
        {
            targetUserId = mgrC.Id,
            messageAr = "إشعار جانبي مرفوض"
        });
        notifyBlocked.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await notifyBlocked.Content.ReadAsStringAsync()).Should().Contain("BR-COMM-SCOPE");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var replyOutboxCount = await db.OutboxMessages.AsNoTracking().CountAsync(o => o.EventType == "ReplyPosted");
            replyOutboxCount.Should().BeGreaterThanOrEqualTo(1);
        }

        // 4. Live Delegation (MgrB, the current holder, -> DelegateD with IncludesSigningAuthority + IncludesRoutingReply)
        var delResp = await adminClient.PostAsJsonAsync("/api/admin/governance/delegations", new
        {
            delegatorUserId = mgrB.Id,
            delegateUserId = delD.Id,
            departmentId = deptBId,
            startDateUtc = DateTimeOffset.UtcNow.AddHours(-2),
            endDateUtc = DateTimeOffset.UtcNow.AddDays(3),
            includesSigningAuthority = true,
            includesRoutingReply = true,
            reasonAr = "تفويض شامل بالإنابة"
        });
        delResp.StatusCode.Should().Be(HttpStatusCode.Created, await delResp.Content.ReadAsStringAsync());
        var delegationDto = (await delResp.Content.ReadFromJsonAsync<IdCodeResp>())!;

        // Overlapping active delegation for same delegator -> 422 BR-DELEGATION-OVERLAP
        var overlapResp = await adminClient.PostAsJsonAsync("/api/admin/governance/delegations", new
        {
            delegatorUserId = mgrB.Id,
            delegateUserId = mgrC.Id,
            departmentId = deptBId,
            startDateUtc = DateTimeOffset.UtcNow.AddHours(-1),
            endDateUtc = DateTimeOffset.UtcNow.AddDays(2),
            includesSigningAuthority = false,
            includesRoutingReply = true,
            reasonAr = "تفويض متداخل مرفوض"
        });
        overlapResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Delegate D sees Mgr B's correspondence in AssignedToMe with IsDelegatedToMe == true & signs "توقيع بالإنابة"
        var delegatedList = await delegateDClient.GetFromJsonAsync<PagedResult<CorrespondenceListItemDto>>("/api/correspondences?queue=AssignedToMe");
        delegatedList!.Items.Should().Contain(i => i.Id == corr.Id && i.IsDelegatedToMe);

        var delSignResp = await delegateDClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
            corr.Id, null, "الأخوة / الجهة الخارجية (ب)", corr.Subject, "محتوى موقع بالإنابة عن مدير التخطيط",
            null, null, null, null, "777888", mgrB.Id, false));
        delSignResp.StatusCode.Should().Be(HttpStatusCode.OK, await delSignResp.Content.ReadAsStringAsync());

        // Cancel delegation -> correspondence disappears from Delegate D's AssignedToMe
        (await adminClient.PostAsync($"/api/admin/governance/delegations/{delegationDto.Id}/cancel", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var afterCancelList = await delegateDClient.GetFromJsonAsync<PagedResult<CorrespondenceListItemDto>>("/api/correspondences?queue=AssignedToMe");
        afterCancelList!.Items.Should().NotContain(i => i.Id == corr.Id);

        (await mgrBClient.PostAsJsonAsync($"/api/signatures/correspondences/{corr.Id}/reissue-revoke", new
        {
            reasonAr = "اختبار الإبطال الموثق قبل إصدار نسخة مصححة"
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var revokedSignatures = await mgrBClient.GetFromJsonAsync<List<DigitalSignatureItemDto>>(
            $"/api/signatures/correspondences/{corr.Id}");
        revokedSignatures.Should().NotBeNull();
        revokedSignatures!.Should().Contain(s => s.Status == DigitalSignatureStatus.RevokedByReissue);

        // 5. Thematic ArchiveFolder + Physical ArchiveBox assignment + DocumentExpiring check
        var folderResp = await mgrAClient.PostAsJsonAsync("/api/archive/folders", new
        {
            parentFolderId = (Guid?)null,
            code = "FLD-DOCS-01",
            nameAr = "الملفات والقرارات",
            departmentId = deptAId,
            defaultRetentionYears = 1
        });
        folderResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var folder = (await folderResp.Content.ReadFromJsonAsync<ArchiveFolderDtoResp>())!;

        var boxResp = await mgrAClient.PostAsJsonAsync("/api/archive/boxes", new
        {
            boxNumber = "BOX-P06-01",
            titleAr = "صندوق الأرشيف رقم 1",
            hijriYear = (short)1448,
            departmentId = deptAId,
            shelfLocation = "ممر 2 - رف ب",
            aisleCode = "A2",
            rackCode = "R1",
            capacity = 50,
            retentionYears = 0
        });
        boxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var box = (await boxResp.Content.ReadFromJsonAsync<ArchiveBoxDtoResp>())!;

        var assignResp = await mgrAClient.PostAsJsonAsync("/api/archive/assign", new
        {
            correspondenceId = corr.Id,
            archiveBoxId = box.Id,
            fileCode = "FILE-1448-01",
            notes = "أرشفة مزدوجة مع مجلد موضوعي",
            archiveFolderId = folder.Id
        });
        assignResp.StatusCode.Should().Be(HttpStatusCode.NoContent, await assignResp.Content.ReadAsStringAsync());

        var folderItems = await mgrAClient.GetFromJsonAsync<List<BoxCorrDtoResp>>($"/api/archive/folders/{folder.Id}/correspondences");
        folderItems.Should().ContainSingle(x => x.CorrespondenceId == corr.Id && x.ArchiveFolderNameAr == "الملفات والقرارات");

        // Trigger SLA & DocumentExpiring worker -> verify DocumentExpiring notification is emitted
        using (var scope = _factory.Services.CreateScope())
        {
            var slaWorker = scope.ServiceProvider.GetRequiredService<SlaEscalationHostedService>();
            await slaWorker.RunEscalationCycleAsync();
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var expOutbox = await db.OutboxMessages.AsNoTracking().CountAsync(o => o.EventType == "DocumentExpiring");
            expOutbox.Should().BeGreaterThanOrEqualTo(1);
        }
    }

    private static async Task LoginAsync(HttpClient client, string username, string password, string app)
    {
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, password, app, "QA-HOST"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var auth = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
    }

    private static async Task LoginAndChangeAppPasswordAsync(HttpClient client, string username, string initPw, string newPw)
    {
        await LoginAsync(client, username, initPw, "DesktopWpf");
        var ch = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(initPw, newPw));
        ch.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await LoginAsync(client, username, newPw, "DesktopWpf");
    }

    private static async Task<CreatedUserResp> CreateUserAsync(
        HttpClient adminClient,
        Guid deptId,
        Guid roleId,
        string empNo,
        string fullName,
        string username,
        string password,
        bool signingEnabled,
        string? pin)
    {
        var resp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = empNo,
            fullNameAr = fullName,
            jobTitleAr = "مدير",
            departmentId = deptId,
            username,
            initialPassword = password,
            roleTemplateId = roleId,
            rlsScopeLevel = 2,
            maxClearanceLevel = 4,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            allowedHijriYears = new[] { (short)1448 },
            isSigningEnabled = signingEnabled,
            signingAuthorityLevel = (byte)2,
            printedTitleAr = fullName,
            temporarySigningPin = pin,
            mustChangeSigningPin = true
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<CreatedUserResp>())!;
    }

    private static async Task<Guid> CreateExtAsync(HttpClient client, string code, string name)
    {
        var resp = await client.PostAsJsonAsync("/api/directory/external-entities", new
        {
            code,
            nameAr = name,
            entityTypeAr = "جهة حكومية",
            governorateAr = "المنطقة الوسطى"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<IdNameResp>())!.Id;
    }
}
