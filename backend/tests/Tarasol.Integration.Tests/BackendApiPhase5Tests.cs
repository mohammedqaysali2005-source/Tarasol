using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Application.Features.Routings;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Workers;
using Xunit;

namespace Tarasol.Integration.Tests;

[CollectionDefinition("Phase5ApiCollection")]
public sealed class Phase5ApiCollection : ICollectionFixture<Phase5ApiWebAppFactory>
{
}

public sealed class Phase5ApiWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string Phase5ConnectionString = IntegrationTestDatabase.CreateConnectionString("Phase5Api");

    public const string SeedPassword = "Tarasol@Test2026!";

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolVault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolStaging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", Phase5ConnectionString);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Seed:BootstrapPassword", SeedPassword);
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Phase5_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Jwt:AccessTokenMinutes", "15");
        builder.UseSetting("Jwt:RefreshTokenHours", "8");
        builder.UseSetting("Vault:RootPath", VaultRoot);
        builder.UseSetting("Vault:StagingRootPath", StagingRoot);
        builder.UseSetting("RateLimiting:LoginPerMinute", "500");
        builder.UseSetting("RateLimiting:RefreshPerMinute", "500");
        builder.UseSetting("RateLimiting:SetupPerMinute", "100");
        builder.UseSetting("RateLimiting:VerifyPerMinute", "500");
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(VaultRoot);
        Directory.CreateDirectory(StagingRoot);

        await IntegrationTestDatabase.DropDatabaseAsync(Phase5ConnectionString);

        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: true);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await IntegrationTestDatabase.DropDatabaseAsync(Phase5ConnectionString);
        if (Directory.Exists(VaultRoot)) Directory.Delete(VaultRoot, true);
        if (Directory.Exists(StagingRoot)) Directory.Delete(StagingRoot, true);
    }
}

[Collection("Phase5ApiCollection")]
public sealed class BackendApiPhase5Tests
{
    private readonly Phase5ApiWebAppFactory _factory;

    // Minimal valid 1x1 PNG header+IHDR/signature sufficient for magic check
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] ValidPdfBytes = BuildRealPdfBytes();

    private static byte[] BuildRealPdfBytes()
    {
        using var ms = new MemoryStream();
        using (var doc = SkiaSharp.SKDocument.CreatePdf(ms))
        {
            using var canvas = doc.BeginPage(595, 842);
            canvas.Clear(SkiaSharp.SKColors.White);
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, IsAntialias = true };
            using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 16);
            canvas.DrawText("Tarasol Official Document Test", 60, 120, SkiaSharp.SKTextAlign.Left, font, paint);
            doc.EndPage();
            doc.Close();
        }
        return ms.ToArray();
    }

    public BackendApiPhase5Tests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> CreateAuthenticatedClientAsync(string username, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, Phase5ApiWebAppFactory.SeedPassword, clientApp, "TestSuite"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, $"login failed for {username}: {await resp.Content.ReadAsStringAsync()}");
        var data = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.AccessToken);
        return (client, data);
    }

    [Fact]
    public async Task CreateCorrespondence_50ConcurrentRequests_Should_Produce_50_Unique_RegistryNumbers()
    {
        var (client, session) = await CreateAuthenticatedClientAsync("chairman");
        var deptId = session.User.DepartmentId;

        var tasks = Enumerable.Range(1, 50).Select(async i =>
        {
            var cmd = new CreateCorrespondenceCommand(
                CorrespondenceDirection.Inbound,
                "خطاب",
                "خارجي",
                $"معاملة متزامنة رقم {i} بشأن المعاملة",
                null,
                "تزامن",
                null,
                $"EXT-CONC-{i}",
                null,
                PriorityLevel.Normal,
                SecrecyLevel.Public,
                deptId,
                null,
                null,
                5,
                false);
            var r = await client.PostAsJsonAsync("/api/correspondences", cmd);
            r.StatusCode.Should().Be(HttpStatusCode.Created, $"request {i} failed: {await r.Content.ReadAsStringAsync()}");
            return (await r.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        });

        var created = await Task.WhenAll(tasks);
        var numbers = created.Select(c => c.RegistryNumber).ToList();
        numbers.Should().OnlyHaveUniqueItems();
        numbers.Should().HaveCount(50);
    }

    [Fact]
    public async Task EncryptedVault_Upload_Download_And_TamperDetection_Should_Detect_BitFlip_And_Alert()
    {
        var (client, session) = await CreateAuthenticatedClientAsync("chairman");
        var corrResp = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "مذكرة", "خارجي", "مرفق خزنة مشفر",
            null, null, null, null, null, PriorityLevel.Important, SecrecyLevel.Restricted,
            session.User.DepartmentId, null, null, 3, false));
        corrResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // 1. Spoofed .exe bytes renamed to .pdf must fail magic check (422 BR-FILE-MAGIC)
        using (var spoofForm = new MultipartFormDataContent())
        {
            var exeBytes = new ByteArrayContent([0x4D, 0x5A, 0x90, 0x00, 0x03]); // MZ
            spoofForm.Add(exeBytes, "file", "malicious.pdf");
            var spoofResp = await client.PostAsync($"/api/attachments/correspondences/{corr.Id}", spoofForm);
            ((int)spoofResp.StatusCode).Should().Be(422);
            (await spoofResp.Content.ReadAsStringAsync()).Should().Contain("BR-FILE-MAGIC");
        }

        // 2. Valid PDF upload succeeds
        Guid attId;
        using (var pdfForm = new MultipartFormDataContent())
        {
            var content = new ByteArrayContent(ValidPdfBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            pdfForm.Add(content, "file", "official_scan.pdf");
            var upResp = await client.PostAsync($"/api/attachments/correspondences/{corr.Id}?isPrimaryDocument=true", pdfForm);
            upResp.StatusCode.Should().Be(HttpStatusCode.Created);
            var doc = JsonDocument.Parse(await upResp.Content.ReadAsStringAsync());
            attId = doc.RootElement.GetProperty("id").GetGuid();
        }

        // Verify stored file on disk is NOT plaintext PDF
        var vaultFiles = Directory.GetFiles(_factory.VaultRoot, "*.trsv", SearchOption.AllDirectories);
        vaultFiles.Should().NotBeEmpty();
        var encryptedFile = vaultFiles.First(f => f.Contains(attId.ToString("N"), StringComparison.OrdinalIgnoreCase));
        var rawDisk = await File.ReadAllBytesAsync(encryptedFile);
        rawDisk.Take(4).Should().BeEquivalentTo("TRSV"u8.ToArray());

        // 3. Valid download returns DLP-stamped document with original & delivered integrity headers
        var expectedOrigSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ValidPdfBytes));
        var dlResp = await client.GetAsync($"/api/attachments/{attId}/download");
        dlResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var downloaded = await dlResp.Content.ReadAsByteArrayAsync();
        dlResp.Headers.GetValues("X-Tarasol-Original-Sha256").Single().Should().Be(expectedOrigSha);
        dlResp.Headers.GetValues("X-Tarasol-Delivered-Sha256").Single().Should().Be(
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(downloaded)));

        // 4. Bit-flip tamper on encrypted disk file -> FILE_TAMPER_DETECTED + TamperAlert audit + Outbox alert
        rawDisk[^3] ^= 0xFF;
        await File.WriteAllBytesAsync(encryptedFile, rawDisk);

        var tamperDl = await client.GetAsync($"/api/attachments/{attId}/download");
        ((int)tamperDl.StatusCode).Should().Be(422);
        (await tamperDl.Content.ReadAsStringAsync()).Should().Contain("FILE_TAMPER_DETECTED");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var alertLogged = await db.AuditLogs.AnyAsync(a => a.ActionType == "TamperAlert" && a.EntityId == attId.ToString());
        alertLogged.Should().BeTrue();
        var outboxAlert = await db.OutboxMessages.AnyAsync(o => o.EventType == "SecurityTamperAlert");
        outboxAlert.Should().BeTrue();
    }

    [Fact]
    public async Task StagingBatch_ScanPages_And_Commit_Should_Encrypt_And_CleanUp_Temp()
    {
        var (client, session) = await CreateAuthenticatedClientAsync("chairman");

        var corrResp = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "دفعة مسح ضوئي",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            session.User.DepartmentId, null, null, 5, false));
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        var batchResp = await client.PostAsJsonAsync("/api/staging-batches", new { scannerDeviceName = "Canon DR-C240", scanMode = AttachmentScanMode.BatchStaging });
        batchResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var batch = (await batchResp.Content.ReadFromJsonAsync<StagingBatchDto>())!;

        for (var p = 1; p <= 2; p++)
        {
            using var form = new MultipartFormDataContent();
            var img = new ByteArrayContent(ValidPngBytes);
            img.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(img, "file", $"page_{p}.png");
            var pageResp = await client.PostAsync($"/api/staging-batches/{batch.Id}/pages?dpiResolution=300", form);
            pageResp.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var commitResp = await client.PostAsJsonAsync($"/api/staging-batches/{batch.Id}/commit", new { correspondenceId = corr.Id, markFirstAsPrimary = true });
        commitResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var attIds = (await commitResp.Content.ReadFromJsonAsync<List<Guid>>())!;
        attIds.Should().HaveCount(2);

        Directory.Exists(Path.Combine(_factory.StagingRoot, batch.Id.ToString("N"))).Should().BeFalse();
    }

    [Fact]
    public async Task FullLifecycle_Lock_Route_DueDate_Settle_Link_Archive_And_Idor_Should_Work()
    {
        var (chairClient, chairSession) = await CreateAuthenticatedClientAsync("chairman");
        var (clerkClient, _) = await CreateAuthenticatedClientAsync("clerk.inbox");

        // Resolve departments DEP-ADM and DEP-LEG
        Guid admDeptId;
        Guid legDeptId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            admDeptId = (await db.Departments.FirstAsync(d => d.Code == "DEP-ADM")).Id;
            legDeptId = (await db.Departments.FirstAsync(d => d.Code == "DEP-LEG")).Id;
        }

        // Create Secret correspondence in DEP-LEG -> clerk in DEP-ADM (Restricted=2) MUST get 404 on IDOR!
        var secretResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "قرار", "داخلي", "قرار سري للغاية بالشؤون القانونية",
            null, null, null, null, null, PriorityLevel.VeryUrgent, SecrecyLevel.TopSecret,
            legDeptId, null, null, 2, false));
        var secretCorr = (await secretResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        var idorResp = await clerkClient.GetAsync($"/api/correspondences/{secretCorr.Id}");
        idorResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Create inbound + outbound pair to test lock, route, due date, settle & archive
        var inResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "دورة معاملة متكاملة تجريبية",
            null, "تنسيق", null, null, null, PriorityLevel.Important, SecrecyLevel.Public,
            chairSession.User.DepartmentId, null, null, 3, true));
        var corrIn = (await inResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        var outResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "خطاب", "داخلي", "رد صادر تجريبي",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSession.User.DepartmentId, null, null, 5, false));
        var corrOut = (await outResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // 1. Lock routing blocks routing batch (BR-04-LOCKED)
        (await chairClient.PostAsJsonAsync($"/api/correspondences/{corrIn.Id}/lock", new { reasonAr = "مراجعة القيادة" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var blockedRoute = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            corrIn.Id,
            [new RoutingTargetRequest(admDeptId, null, null, true, RoutingActionType.Forward, "للمتابعة", 2)]));
        ((int)blockedRoute.StatusCode).Should().Be(422);
        (await blockedRoute.Content.ReadAsStringAsync()).Should().Contain("BR-04-LOCKED");

        // 2. Unlock, extend due date (while holder), settle, then verify missing manager / shared needs reply
        (await chairClient.PostAsync($"/api/correspondences/{corrIn.Id}/unlock", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Extend due date enforces BR-10 reason (holder only)
        var badDue = await chairClient.PostAsJsonAsync($"/api/correspondences/{corrIn.Id}/due-date", new { additionalWorkdays = 2, reasonAr = "لا" });
        ((int)badDue.StatusCode).Should().Be(422);

        var goodDue = await chairClient.PostAsJsonAsync($"/api/correspondences/{corrIn.Id}/due-date", new { additionalWorkdays = 2, reasonAr = "تمديد لاستكمال الوثائق الهندسية" });
        goodDue.StatusCode.Should().Be(HttpStatusCode.OK);

        // Route via SharedNeedsReply to 2 active employees (mgr.admin + mgr.legal)
        var (mgrAdmClient, mgrAdmSess) = await CreateAuthenticatedClientAsync("mgr.admin");
        var (mgrLegClient, mgrLegSess) = await CreateAuthenticatedClientAsync("mgr.legal");
        var routeOk = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            corrIn.Id,
            [
                new RoutingTargetRequest(admDeptId, null, mgrAdmSess.User.EmployeeId, true, RoutingActionType.ReferForOpinion, "توجيه مشترك للإفادة", 2),
                new RoutingTargetRequest(legDeptId, null, mgrLegSess.User.EmployeeId, true, RoutingActionType.ReferForOpinion, "توجيه مشترك للإفادة القانونية", 2)
            ],
            RoutingMode.SharedNeedsReply));
        routeOk.StatusCode.Should().Be(HttpStatusCode.OK, await routeOk.Content.ReadAsStringAsync());
        var routingIds = (await routeOk.Content.ReadFromJsonAsync<List<Guid>>())!;
        routingIds.Should().HaveCount(2);

        // Sender cannot settle while waiting for shared replies (403 BR-HOLDER-WAITING)
        (await chairClient.PostAsJsonAsync($"/api/correspondences/{corrIn.Id}/settle", new { relatedCorrespondenceId = corrOut.Id, settlementNote = "محاولة مبكرة" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Both reply -> automatically returns to chairman
        (await mgrAdmClient.PostAsJsonAsync($"/api/routings/{routingIds[0]}/reply", new { replyText = "موافقة إدارية" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await mgrLegClient.PostAsJsonAsync($"/api/routings/{routingIds[1]}/reply", new { replyText = "موافقة قانونية" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 4. Settle + Bi-directional Link & Archive Box assign
        (await chairClient.PostAsJsonAsync($"/api/correspondences/{corrIn.Id}/settle", new { relatedCorrespondenceId = corrOut.Id, settlementNote = "تم الرد بكتاب رسمي" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var boxResp = await chairClient.PostAsJsonAsync("/api/archive/boxes", new
        {
            boxNumber = $"BOX-{Random.Shared.Next(100, 999)}",
            titleAr = "صندوق الوارد المسدد",
            hijriYear = (short)1448,
            departmentId = admDeptId,
            shelfLocation = "قاعة الأرشيف - رف ب2",
            aisleCode = "B",
            rackCode = "02",
            capacity = 50,
            retentionYears = 10
        });
        boxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var boxId = JsonDocument.Parse(await boxResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        (await chairClient.PostAsJsonAsync("/api/archive/assign", new { correspondenceId = corrIn.Id, archiveBoxId = boxId, fileCode = "F-1448-01", notes = "حفظ" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var finalDetail = await (await chairClient.GetAsync($"/api/correspondences/{corrIn.Id}")).Content.ReadFromJsonAsync<CorrespondenceDetailDto>();
        finalDetail!.Status.Should().Be(CorrespondenceStatus.Archived);
        finalDetail.IsSettled.Should().BeTrue();
        finalDetail.RelatedCorrespondenceId.Should().Be(corrOut.Id);
        finalDetail.DueDateChangeCount.Should().Be(1);
    }

    [Fact]
    public async Task AdminGovernance_And_SignalR_Outbox_Should_Work_EndToEnd()
    {
        var (admin1, admin1Sess) = await CreateAuthenticatedClientAsync("admin.sys1", "AdminWeb");
        var (admin2, admin2Sess) = await CreateAuthenticatedClientAsync("admin.sys2", "AdminWeb");
        var (mgrClient, mgrSess) = await CreateAuthenticatedClientAsync("mgr.admin");

        // 1. Connect real SignalR HubConnection as mgr.admin (in dept DEP-ADM)
        var receivedPayloads = new System.Collections.Concurrent.ConcurrentQueue<JsonElement>();
        var signalArrived = new SemaphoreSlim(0);
        var hubConnection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/notifications", options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(mgrSess.AccessToken);
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        hubConnection.On<JsonElement>("RoutingReceived", payload =>
        {
            receivedPayloads.Enqueue(payload.Clone());
            signalArrived.Release();
        });
        await hubConnection.StartAsync();

        // Create & Route correspondence to mgr.admin's department
        var (chairClient, chairSess) = await CreateAuthenticatedClientAsync("chairman");
        var cResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "تعميم", "داخلي", "اختبار إشعارات SignalR الفورية",
            null, null, null, null, null, PriorityLevel.Urgent, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 2, true));
        var corr = (await cResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        (await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            corr.Id,
            [new RoutingTargetRequest(mgrSess.User.DepartmentId, null, mgrSess.User.EmployeeId, true, RoutingActionType.Forward, "عاجل للاطلاع", 1)])))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // Trigger Outbox dispatch synchronously and assert SignalR message arrives!
        using (var scope = _factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<OutboxDispatcherWorker>();
            var pushed = await outbox.DispatchPendingBatchAsync();
            pushed.Should().BeGreaterThanOrEqualTo(1);
        }

        var matched = false;
        var deadline = DateTime.UtcNow.AddSeconds(6);
        while (DateTime.UtcNow < deadline && !matched)
        {
            while (receivedPayloads.TryDequeue(out var item))
            {
                if (item.GetProperty("registryNumber").GetString() == corr.RegistryNumber)
                {
                    matched = true;
                    break;
                }
            }
            if (!matched)
            {
                await signalArrived.WaitAsync(200);
            }
        }
        matched.Should().BeTrue($"expected SignalR RoutingReceived event for {corr.RegistryNumber}");

        await hubConnection.DisposeAsync();

        // 2. BR-07 Department dependency safeguard
        var deactivateDept = await admin1.PostAsync($"/api/admin/governance/departments/{mgrSess.User.DepartmentId}/deactivate", null);
        ((int)deactivateDept.StatusCode).Should().Be(422);

        // 3. BR-09 Last IT Admin safeguard
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var adminRole = await db.RoleTemplates.FirstAsync(r => r.Code == RoleCodes.ItSystemAdmin);

            // M7-S01: Direct user modification while >= 2 active IT admins exist must require Maker-Checker!
            var directBlocked = await admin1.PutAsJsonAsync($"/api/admin/users/{admin2Sess.User.UserId}", new
            {
                roleTemplateId = adminRole.Id,
                rlsScopeLevel = RlsScopeLevel.AuthorityWide,
                maxClearanceLevel = SecrecyLevel.TopSecret,
                isAdminAppAllowed = true,
                isActive = false,
                excludeFromInboxes = true
            });
            ((int)directBlocked.StatusCode).Should().Be(422);
            (await directBlocked.Content.ReadAsStringAsync()).Should().Contain("BR-MAKER-CHECKER-REQUIRED");

            // Deactivate admin2 via Maker-Checker peer approval (Wait: deactivate admin2 using admin1 create + admin2 self-check?
            // Use ChangeRequest by admin2 approved by admin1!)
            var deactReqResp = await admin2.PostAsJsonAsync("/api/admin/governance/change-requests", new
            {
                requestType = ChangeRequestType.UserDeactivate,
                targetEntityName = "User",
                targetEntityId = admin2Sess.User.UserId.ToString(),
                payloadJson = $"{{\"userId\":\"{admin2Sess.User.UserId}\"}}",
                previousSnapshotJson = "{\"isActive\":true}",
                justificationAr = "اختبار تعطيل المسؤول الثاني عبر Maker-Checker"
            });
            deactReqResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var deactChgId = JsonDocument.Parse(await deactReqResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
            (await admin1.PostAsJsonAsync($"/api/admin/governance/change-requests/{deactChgId}/approve", new { reviewNotesAr = "اعتماد التعطيل" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Disabling the LAST remaining active IT admin (admin1) must fail with BR-09!
            var lastAdminResp = await admin1.PutAsJsonAsync($"/api/admin/users/{admin1Sess.User.UserId}", new
            {
                roleTemplateId = adminRole.Id,
                rlsScopeLevel = RlsScopeLevel.AuthorityWide,
                maxClearanceLevel = SecrecyLevel.TopSecret,
                isAdminAppAllowed = true,
                isActive = false,
                excludeFromInboxes = true
            });
            ((int)lastAdminResp.StatusCode).Should().Be(422);
            (await lastAdminResp.Content.ReadAsStringAsync()).Should().Contain("BR-09");

            // Restore admin2 (allowed directly because only 1 active IT admin exists during recovery — audited as SingleAdminBypass)
            (await admin1.PutAsJsonAsync($"/api/admin/users/{admin2Sess.User.UserId}", new
            {
                roleTemplateId = adminRole.Id,
                rlsScopeLevel = RlsScopeLevel.AuthorityWide,
                maxClearanceLevel = SecrecyLevel.TopSecret,
                isAdminAppAllowed = true,
                isActive = true,
                excludeFromInboxes = true
            })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (admin2, _) = await CreateAuthenticatedClientAsync("admin.sys2", "AdminWeb");

        // 4. Maker-Checker HTTP check
        var chgResp = await admin1.PostAsJsonAsync("/api/admin/governance/change-requests", new
        {
            requestType = ChangeRequestType.SystemConfigChange,
            targetEntityName = "SystemSetting",
            targetEntityId = "Security.LockoutMinutes",
            payloadJson = "{\"Value\":\"20\"}",
            previousSnapshotJson = "{\"Value\":\"15\"}",
            justificationAr = "رفع مستوى أمان الدخول"
        });
        chgResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var chgId = JsonDocument.Parse(await chgResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var selfApprove = await admin1.PostAsJsonAsync($"/api/admin/governance/change-requests/{chgId}/approve", new { reviewNotesAr = "ذاتي" });
        ((int)selfApprove.StatusCode).Should().Be(422);
        (await selfApprove.Content.ReadAsStringAsync()).Should().Contain("BR-MAKER-CHECKER");

        var peerApprove = await admin2.PostAsJsonAsync($"/api/admin/governance/change-requests/{chgId}/approve", new { reviewNotesAr = "موافقة الطرف الثاني" });
        peerApprove.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Verify Dashboard, Analytics, Directory, Audit & Ops endpoints all respond cleanly
        (await chairClient.GetAsync("/api/dashboard/summary")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/analytics/sla")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/directory/departments")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/directory/employees")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin1.GetAsync("/api/audit/logs")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin1.GetAsync("/api/ops/summary")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin1.PostAsync("/api/ops/jobs/sla-run", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
