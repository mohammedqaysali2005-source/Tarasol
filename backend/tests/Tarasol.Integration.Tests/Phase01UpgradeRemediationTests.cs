using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;
using Tarasol.Infrastructure.Services;
using Tarasol.Infrastructure.Storage;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase01UpgradeRemediationTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase01UpgradeRemediationTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private sealed class ProdMissingSecretsFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", Phase5ApiWebAppFactory.Phase5ConnectionString);
            builder.UseSetting("Database:AutoInitializeOnStartup", "false");
            builder.UseSetting("Jwt:SigningKey", "Tarasol_Valid_Jwt_Key_32_Bytes_Minimum_Value_2026!!");
        }
    }

    private sealed class TestHostEnv(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "Tarasol.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username, string password = Phase5ApiWebAppFactory.SeedPassword, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, password, clientApp, "Phase01Suite"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, $"login failed for {username}: {await resp.Content.ReadAsStringAsync()}");
        var data = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.AccessToken);
        return (client, data);
    }

    [Fact]
    public void C01_Production_Must_Fail_Fast_Without_Vault_Or_Hmac_Secrets()
    {
        using var prodFactory = new ProdMissingSecretsFactory();
        Action start = () => _ = prodFactory.CreateClient();
        start.Should().Throw<Exception>();

        var emptyCfg = new ConfigurationBuilder().Build();
        var prodEnv = new TestHostEnv(Environments.Production);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IServerClock>();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        var dapper = scope.ServiceProvider.GetRequiredService<IDapperReadDbConnection>();
        var hijriClock = scope.ServiceProvider.GetRequiredService<IHijriClockService>();
        var barcode = scope.ServiceProvider.GetRequiredService<IBarcodeGenerator>();

        var tempVault = Path.Combine(Path.GetTempPath(), $"VaultProdTest_{Guid.NewGuid():N}");
        var cfgOnlyRoot = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Vault:RootPath"] = tempVault })
            .Build();

        try
        {
            Action createVaultProd = () => _ = new EncryptedFileVaultService(cfgOnlyRoot, db, clock, prodEnv);
            createVaultProd.Should().Throw<InvalidOperationException>().WithMessage("*Vault:MasterKeyBase64*");

            Action createBarcodeProd = () => _ = new BarcodeGeneratorService(emptyCfg, prodEnv);
            createBarcodeProd.Should().Throw<InvalidOperationException>().WithMessage("*Security:QrHmacSecret*");

            var dapperSvc = new DapperReportDataService(dapper, currentUser, hijriClock);
            Action createReportProd = () => _ = new ReportGeneratorService(db, dapperSvc, barcode, currentUser, clock, hijriClock, emptyCfg, prodEnv);
            createReportProd.Should().Throw<InvalidOperationException>().WithMessage("*Security:QrHmacSecret*");

            // Providing explicit valid 32-byte key + secret in Production succeeds cleanly
            var masterKey32 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var validProdCfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vault:RootPath"] = tempVault,
                    ["Vault:MasterKeyBase64"] = masterKey32,
                    ["Security:QrHmacSecret"] = "Tarasol_Prod_QR_HMAC_Key_Verified_32Bytes!"
                })
                .Build();

            _ = new EncryptedFileVaultService(validProdCfg, db, clock, prodEnv);
            _ = new BarcodeGeneratorService(validProdCfg, prodEnv);
            _ = new ReportGeneratorService(db, dapperSvc, barcode, currentUser, clock, hijriClock, validProdCfg, prodEnv);
        }
        finally
        {
            if (Directory.Exists(tempVault)) Directory.Delete(tempVault, true);
        }
    }

    [Fact]
    public async Task C02_UpdateAccess_Rls_Change_Immediately_Revokes_Session_And_Broadcasts_SignalR()
    {
        var (adminClient, _) = await LoginAsync("admin.sys1", clientApp: "AdminWeb");
        var (clerkClient, clerkSess) = await LoginAsync("clerk.inbox");

        var revokedEvents = new ConcurrentQueue<JsonElement>();
        var signalArrived = new SemaphoreSlim(0);
        var hub = new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/notifications", options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(clerkSess.AccessToken);
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        hub.On<JsonElement>("SessionRevoked", payload =>
        {
            revokedEvents.Enqueue(payload.Clone());
            signalArrived.Release();
        });
        await hub.StartAsync();

        Guid roleId;
        RlsScopeLevel origRls;
        SecrecyLevel origClearance;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var clerk = await db.Users.FirstAsync(u => u.Username == "clerk.inbox");
            roleId = clerk.RoleTemplateId;
            origRls = clerk.RlsScopeLevel;
            origClearance = clerk.MaxClearanceLevel;
        }

        // M7-S01: When 2+ active IT admins exist, change clerk RLS via Maker-Checker approval (admin2 creates, admin1 approves)
        var (admin2Client, _) = await LoginAsync("admin.sys2", clientApp: "AdminWeb");
        var newRls = origRls == RlsScopeLevel.Department ? RlsScopeLevel.SectionOnly : RlsScopeLevel.Department;
        var directBlocked = await adminClient.PutAsJsonAsync($"/api/admin/users/{clerkSess.User.UserId}", new
        {
            roleTemplateId = roleId,
            rlsScopeLevel = newRls,
            maxClearanceLevel = origClearance,
            isAdminAppAllowed = false,
            isActive = true,
            excludeFromInboxes = false
        });
        ((int)directBlocked.StatusCode).Should().Be(422);
        (await directBlocked.Content.ReadAsStringAsync()).Should().Contain("BR-MAKER-CHECKER-REQUIRED");

        var chgRlsResp = await admin2Client.PostAsJsonAsync("/api/admin/governance/change-requests", new
        {
            requestType = ChangeRequestType.UserUpdate,
            targetEntityName = "User",
            targetEntityId = clerkSess.User.UserId.ToString(),
            payloadJson = $"{{\"userId\":\"{clerkSess.User.UserId}\",\"rlsScopeLevel\":{(int)newRls}}}",
            previousSnapshotJson = $"{{\"rlsScopeLevel\":{(int)origRls}}}",
            justificationAr = "اختبار تعديل نطاق RLS عبر Maker-Checker"
        });
        chgRlsResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var chgRlsId = JsonDocument.Parse(await chgRlsResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        var putResp = await adminClient.PostAsJsonAsync($"/api/admin/governance/change-requests/{chgRlsId}/approve", new { reviewNotesAr = "موافقة" });
        putResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Old JWT MUST now fail session validation immediately
        var staleCall = await clerkClient.GetAsync("/api/auth/me");
        staleCall.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // SignalR SessionRevoked event MUST arrive
        (await signalArrived.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue("SignalR SessionRevoked must fire on access change");
        revokedEvents.TryDequeue(out _).Should().BeTrue();
        await hub.DisposeAsync();

        // Check active sessions endpoint + year access endpoint
        var sessionsResp = await adminClient.GetAsync("/api/admin/users/sessions");
        sessionsResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessionsArr = JsonDocument.Parse(await sessionsResp.Content.ReadAsStringAsync()).RootElement;
        sessionsArr.ValueKind.Should().Be(JsonValueKind.Array);

        var yrGetResp = await adminClient.GetAsync($"/api/admin/users/{clerkSess.User.UserId}/year-access");
        yrGetResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var yrPutResp = await adminClient.PutAsJsonAsync($"/api/admin/users/{clerkSess.User.UserId}/year-access", new
        {
            years = new[]
            {
                new { hijriYear = (short)1447, canRead = true, canRegister = false },
                new { hijriYear = (short)1448, canRead = true, canRegister = true }
            }
        });
        yrPutResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Restore clerk.inbox original RLS via Maker-Checker
        var restoreResp = await admin2Client.PostAsJsonAsync("/api/admin/governance/change-requests", new
        {
            requestType = ChangeRequestType.UserUpdate,
            targetEntityName = "User",
            targetEntityId = clerkSess.User.UserId.ToString(),
            payloadJson = $"{{\"userId\":\"{clerkSess.User.UserId}\",\"rlsScopeLevel\":{(int)origRls}}}",
            previousSnapshotJson = $"{{\"rlsScopeLevel\":{(int)newRls}}}",
            justificationAr = "استعادة نطاق RLS"
        });
        var restoreId = JsonDocument.Parse(await restoreResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        (await adminClient.PostAsJsonAsync($"/api/admin/governance/change-requests/{restoreId}/approve", new { reviewNotesAr = "موافقة" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task H01_H04_H05_QueueCase_OptionalGovernorate_BoxCorrs_Seeder_And_ChangeRequestExecution()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var (admin1, admin1Sess) = await LoginAsync("admin.sys1", clientApp: "AdminWeb");
        var (admin2, _) = await LoginAsync("admin.sys2", clientApp: "AdminWeb");

        // 1. H-01 Queue filter case insensitivity
        (await chairClient.GetAsync("/api/correspondences?queue=assignedToMe")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/correspondences?queue=AssignedToMe")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/correspondences?queue=awaitingOthers")).StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. H-04 Optional GovernorateAr in ExternalEntities
        var extCode = $"EXT-P1-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var extResp = await chairClient.PostAsJsonAsync("/api/directory/external-entities", new
        {
            code = extCode,
            nameAr = "مؤسسة اختبار المرحلة الأولى",
            entityTypeAr = "جهة حكومية"
        });
        extResp.StatusCode.Should().Be(HttpStatusCode.OK, await extResp.Content.ReadAsStringAsync());

        // 3. H-04 Dedicated GET /api/archive/boxes/{boxId}/correspondences
        var box1Resp = await chairClient.PostAsJsonAsync("/api/archive/boxes", new
        {
            boxNumber = $"BOX-P1-A-{Random.Shared.Next(100, 999)}",
            titleAr = "صندوق المرحلة الأولى أ",
            hijriYear = (short)1448,
            departmentId = chairSess.User.DepartmentId,
            shelfLocation = "A-01",
            capacity = 50,
            retentionYears = 10
        });
        box1Resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var box1Id = JsonDocument.Parse(await box1Resp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var c1Resp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "معاملة داخل الصندوق أ",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 5, false));
        c1Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var c1 = (await c1Resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        var c2Resp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "معاملة خارج الصندوق أ",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 5, false));
        c2Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var c2 = (await c2Resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        (await chairClient.PostAsJsonAsync("/api/archive/assign", new
        {
            correspondenceId = c1.Id,
            archiveBoxId = box1Id,
            fileCode = "F-P1-01",
            notes = "أرشفة اختبارية"
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var boxCorrsResp = await chairClient.GetAsync($"/api/archive/boxes/{box1Id}/correspondences");
        boxCorrsResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var boxCorrsJson = JsonDocument.Parse(await boxCorrsResp.Content.ReadAsStringAsync()).RootElement;
        boxCorrsJson.GetArrayLength().Should().Be(1);
        boxCorrsJson[0].GetProperty("correspondenceId").GetGuid().Should().Be(c1.Id);
        boxCorrsJson.ToString().Should().NotContain(c2.Id.ToString());

        // 4. Seeder cleanup check (seeded department cleanup check)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var depts = await db.Departments.AsNoTracking().Select(d => d.NameAr).ToListAsync();
            depts.Should().NotContain(name => name.Contains("القسم الملغى"));
            depts.Should().Contain(name => name.Contains("عمليات والتوثيق"));

            // Recurring holiday expansion across multiple years
            var hijriClock = scope.ServiceProvider.GetRequiredService<IHijriClockService>();
            var (_, _, _, holidays) = await hijriClock.GetCalendarContextAsync();
            holidays.Should().Contain(new DateOnly(2026, 9, 26));
            holidays.Should().Contain(new DateOnly(2027, 9, 26));
        }

        // 5. Transactional ChangeRequestExecutor (OrgUnitChange) + AuditLog check
        var deptCode = $"DEP-CR-{Random.Shared.Next(100, 999)}";
        var chgResp = await admin1.PostAsJsonAsync("/api/admin/governance/change-requests", new
        {
            requestType = ChangeRequestType.OrgUnitChange,
            targetEntityName = "Department",
            targetEntityId = (string?)null,
            payloadJson = JsonSerializer.Serialize(new { code = deptCode, nameAr = "وحدة تنفيذ التغيير المعتمد", displayOrder = 99 }),
            previousSnapshotJson = "{}",
            justificationAr = "اختبار تنفيذ طلب التغيير الفعلي عبر المعاملات"
        });
        chgResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var chgId = JsonDocument.Parse(await chgResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var approveResp = await admin2.PostAsJsonAsync($"/api/admin/governance/change-requests/{chgId}/approve", new
        {
            reviewNotesAr = "اعتماد وتنفيذ فعلي"
        });
        approveResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var createdDept = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Code == deptCode);
            createdDept.Should().NotBeNull("approving OrgUnitChange request must actually create the department");
            createdDept!.NameAr.Should().Be("وحدة تنفيذ التغيير المعتمد");
        }

        // 6. Report RPT-28 + RPT-15 + RPT-27 + /api/analytics/sla all work cleanly
        (await admin1.PostAsJsonAsync("/api/reports/RPT-28/generate?format=1", new ReportFilterRequest())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.PostAsJsonAsync("/api/reports/RPT-15/generate?format=1", new ReportFilterRequest(HijriYear: 1448))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.PostAsJsonAsync("/api/reports/RPT-27/generate?format=1", new ReportFilterRequest(HijriYear: 1448))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await chairClient.GetAsync("/api/analytics/sla")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
