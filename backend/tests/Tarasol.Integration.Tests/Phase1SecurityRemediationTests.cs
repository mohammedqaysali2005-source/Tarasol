using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using Serilog.Parsing;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Logging;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Services;
using Tarasol.Infrastructure.Storage;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("SqlServerIntegration")]
public sealed class Phase1SecurityRemediationTests : IClassFixture<Phase5ApiWebAppFactory>
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase1SecurityRemediationTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp,
            deviceName = "Phase1SecTest"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task M1_S01_ItAdmin_Rejected_On_DesktopWpf_And_InvalidClientApp_Rejected()
    {
        var client = _factory.CreateClient();

        var desktopResp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "admin.sys1",
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "DesktopWpf",
            deviceName = "HackPC"
        });
        desktopResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await desktopResp.Content.ReadAsStringAsync()).Should().Contain("BR-ADMIN-DESKTOP-FORBIDDEN");

        var bogusApp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "chairman",
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "MobileHacked",
            deviceName = "HackPhone"
        });
        bogusApp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await bogusApp.Content.ReadAsStringAsync()).Should().Contain("BR-CLIENT-APP");
    }

    [Fact]
    public async Task M1_S03_RefreshToken_Reuse_Revokes_Session()
    {
        var anon = _factory.CreateClient();
        var loginResp = await anon.PostAsJsonAsync("/api/auth/login", new
        {
            username = "clerk.inbox",
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "DesktopWpf",
            deviceName = "ReuseTest"
        });
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = (await loginResp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;

        var rot1 = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = login.RefreshToken });
        rot1.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = (await rot1.Content.ReadFromJsonAsync<AuthLoginResponse>())!;

        // Replaying old rotated refresh token must fail AND revoke the entire session!
        var replay = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = login.RefreshToken });
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var useRevoked = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = refreshed.RefreshToken });
        useRevoked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void M8_S04_RedactingEnricher_And_Formatter_Strip_Secrets_Nested_And_QueryTokens()
    {
        var raw = "GET /hubs/notifications?access_token=eyJhbGciOiJIUzI1NiJ9.secret&x=1 Password=SuperSecret123! SigningPin=987654";
        var cleaned = SensitiveDataRedactingEnricher.SanitizeString(raw);
        cleaned.Should().NotContain("eyJhbGciOiJIUzI1NiJ9");
        cleaned.Should().NotContain("SuperSecret123");
        cleaned.Should().NotContain("987654");
        cleaned.Should().Contain("[REDACTED]");

        var enricher = new SensitiveDataRedactingEnricher();
        var evt = new LogEvent(
            DateTimeOffset.UtcNow,
            LogEventLevel.Information,
            new InvalidOperationException("Pwd=DbSecretValue;User=sa"),
            new MessageTemplateParser().Parse("Test {@Payload}"),
            [
                new LogEventProperty("Payload", new StructureValue(
                [
                    new LogEventProperty("signingPin", new ScalarValue("654321")),
                    new LogEventProperty("safeField", new ScalarValue("ok"))
                ]))
            ]);

        enricher.Enrich(evt, new DummyPropFactory());
        var sw = new StringWriter();
        new RedactingCompactJsonFormatter().Format(evt, sw);
        var formatted = sw.ToString();
        formatted.Should().NotContain("654321");
        formatted.Should().NotContain("DbSecretValue");
        formatted.Should().Contain("ok");
    }

    [Fact]
    public async Task M5_S01_M7_S02_M8_S02_AuditInterceptor_And_ChangeRequest_Redact_Secrets()
    {
        var redacted = AuditSaveChangesInterceptor.RedactSensitiveJson(
            """{"username":"test","initialPassword":"PlainPassword!99","signingPinHash":"abc","nested":{"apiKey":"key123"}}""");
        redacted.Should().NotContain("PlainPassword!99");
        redacted.Should().NotContain("abc");
        redacted.Should().NotContain("key123");
        redacted.Should().Contain("[REDACTED]");

        var (admin1, _) = await LoginAsync("admin.sys1", "AdminWeb");
        var resp = await admin1.PostAsJsonAsync("/api/admin/governance/change-requests", new
        {
            requestType = ChangeRequestType.UserCreate,
            targetEntityName = "User",
            targetEntityId = (string?)null,
            payloadJson = """{"username":"no.plain.pwd","fullNameAr":"تجربة","employeeNumber":"EMP-SEC-99","initialPassword":"VerySecret@2026!","roleCode":"RegistryClerk"}""",
            previousSnapshotJson = (string?)null,
            justificationAr = "اختبار عدم حفظ كلمة المرور بنص واضح"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = await resp.Content.ReadAsStringAsync();
        body.Should().NotContain("VerySecret@2026!");

        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var stored = await db.GovernanceChangeRequests.AsNoTracking().FirstAsync(x => x.Id == id);
        stored.PayloadJson.Should().NotContain("VerySecret@2026!");
        stored.PayloadJson.Should().Contain("passwordHash");

        var auditHits = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == id.ToString())
            .ToListAsync();
        foreach (var a in auditHits)
        {
            (a.NewValuesJson ?? string.Empty).Should().NotContain("VerySecret@2026!");
        }
    }

    [Fact]
    public void M8_S01_M4_S02_SvgValidator_And_VaultPrefixConfusion_Rejected()
    {
        var evilSvg = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><foreignObject><body onload='alert(1)'></body></foreignObject></svg>");
        var actSvg = () => AuthorityBrandingService.ValidateSafeSvgXml(evilSvg);
        actSvg.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("LOGO_INVALID_SVG");

        var safeSvg = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><circle cx='5' cy='5' r='4'/></svg>");
        AuthorityBrandingService.ValidateSafeSvgXml(safeSvg);

        using var scope = _factory.Services.CreateScope();
        var vault = (EncryptedFileVaultService)scope.ServiceProvider.GetRequiredService<IFileVaultService>();
        var actPath = () => vault.ResolveSafePath("../VaultEvil/secret.trsv");
        actPath.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-PATH-TRAVERSAL");
    }

    [Fact]
    public async Task M2_S01_M2_S05_Clearance_And_Scope_And_LockedGuards_Enforced()
    {
        var (clerkClient, clerkSess) = await LoginAsync("clerk.inbox");
        var (mgrClient, _) = await LoginAsync("mgr.admin");

        // Clerk with Restricted(2) tries creating TopSecret(4) -> 403 BR-CLEARANCE
        var highSecResp = await clerkClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "عام", "جهة خارجية", "محاولة تجاوز السرية",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.TopSecret,
            clerkSess.User.DepartmentId, null, null, null, false, null, null));
        highSecResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Manager creates a Public correspondence, locks it, then tries editing & deleting -> blocked!
        var createdResp = await mgrClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي", "معاملة اختبار حواجز القفل",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            clerkSess.User.DepartmentId, null, null, null, false, null, null));
        createdResp.StatusCode.Should().Be(HttpStatusCode.Created, await createdResp.Content.ReadAsStringAsync());
        var created = (await createdResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        (await mgrClient.PostAsJsonAsync($"/api/correspondences/{created.Id}/lock", new { reasonAr = "تدقيق أمني" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var editLocked = await mgrClient.PutAsJsonAsync($"/api/correspondences/{created.Id}", new
        {
            subject = "تعديل مرفوض",
            classificationAr = "مذكرة",
            priority = PriorityLevel.Normal,
            secrecyLevel = SecrecyLevel.Public,
            needsReply = false
        });
        ((int)editLocked.StatusCode).Should().Be(422);
        (await editLocked.Content.ReadAsStringAsync()).Should().Contain("BR-META-IMMUTABLE");

        var (chairClient, _) = await LoginAsync("chairman");
        var delLocked = await chairClient.DeleteAsync($"/api/correspondences/{created.Id}");
        ((int)delLocked.StatusCode).Should().Be(422);
        (await delLocked.Content.ReadAsStringAsync()).Should().Contain("BR-LOCKED");
    }

    [Fact]
    public async Task M8_S05_M4_S12_M6_S02_SettingsGuard_FolderAclTarget_And_FailClosedReportRoles()
    {
        ReportCatalogDefaults.IsRoleAllowed("{invalid-json", "RegistryClerk").Should().BeFalse();

        var (adminClient, _) = await LoginAsync("admin.sys1", "AdminWeb");
        var lockedSetting = await adminClient.PutAsJsonAsync("/api/admin/config/settings", new
        {
            key = "Workweek.WeekendDays",
            value = "Saturday"
        });
        lockedSetting.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (mgrClient, _) = await LoginAsync("mgr.admin");
        var folderResp = await mgrClient.PostAsJsonAsync("/api/archive/folders", new
        {
            parentFolderId = (Guid?)null,
            code = $"FLD-SEC-{Guid.NewGuid():N}"[..16],
            nameAr = "مجلد اختبار الصلاحيات",
            defaultRetentionYears = 5
        });
        folderResp.StatusCode.Should().Be(HttpStatusCode.Created, await folderResp.Content.ReadAsStringAsync());
        var folderId = JsonDocument.Parse(await folderResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var emptyTarget = await mgrClient.PostAsJsonAsync($"/api/archive/folders/{folderId}/permissions", new
        {
            userId = (Guid?)null,
            roleTemplateId = (Guid?)null,
            canRead = true,
            canDeposit = false,
            canExport = false
        });
        ((int)emptyTarget.StatusCode).Should().Be(422);
        (await emptyTarget.Content.ReadAsStringAsync()).Should().Contain("BR-FOLDER-PERM-TARGET");
    }

    private sealed class DummyPropFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false)
            => new(name, new ScalarValue(value));
    }
}
