using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase10AuditCompletionTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase10AuditCompletionTests(Phase5ApiWebAppFactory factory)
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
            deviceName = "Phase10Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task RegistrationDate_Is_ServerControlled_And_Immutable_Via_Post_And_Put()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var fakePastUtc = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var createResp = await chairClient.PostAsJsonAsync("/api/correspondences", new
        {
            direction = (byte)CorrespondenceDirection.Inbound,
            secrecyLevel = (byte)SecrecyLevel.Public,
            priority = (byte)PriorityLevel.Normal,
            subject = "إثبات قفل تاريخ القيد من الخادم",
            sourceTypeAr = "جهة داخلية",
            ownerDepartmentId = chairSess.User.DepartmentId,
            classificationAr = "عام",
            needsReply = false,
            registeredAtUtc = fakePastUtc,
            registeredHijriDate = "1420-01-01"
        });
        createResp.StatusCode.Should().Be(HttpStatusCode.Created, await createResp.Content.ReadAsStringAsync());
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        var originalUtc = created.GetProperty("registeredAtUtc").GetDateTimeOffset();
        var originalHijri = created.GetProperty("registeredHijriDate").GetString();

        originalUtc.Year.Should().BeGreaterThanOrEqualTo(2025);
        originalHijri.Should().NotBe("1420-01-01");

        var putResp = await chairClient.PutAsJsonAsync($"/api/correspondences/{id}", new
        {
            subject = "إثبات قفل تاريخ القيد بعد التعديل",
            classificationAr = "عام",
            priority = (byte)PriorityLevel.Normal,
            secrecyLevel = (byte)SecrecyLevel.Public,
            needsReply = false,
            registeredAtUtc = fakePastUtc,
            registeredHijriDate = "1420-01-01"
        });
        putResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await putResp.Content.ReadAsStringAsync());
        (await putResp.Content.ReadAsStringAsync()).Should().Contain("BR-META-IMMUTABLE");

        var getResp = await chairClient.GetFromJsonAsync<JsonElement>($"/api/correspondences/{id}");
        getResp.GetProperty("registeredAtUtc").GetDateTimeOffset().Should().Be(originalUtc);
        getResp.GetProperty("registeredHijriDate").GetString().Should().Be(originalHijri);
    }

    [Fact]
    public async Task CreateUser_Rolls_Back_Atomically_When_SigningPin_Is_Invalid_M5_B03_M7_B11()
    {
        var (adminClient, _) = await LoginAsync("admin.sys1", "AdminWeb");
        var empNum = $"ATOM-{Guid.NewGuid():N}"[..16];
        var uname = $"atom.{Guid.NewGuid():N}"[..18];

        Guid deptId;
        Guid roleId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            deptId = await db.Departments.Select(d => d.Id).FirstAsync();
            roleId = await db.RoleTemplates.Where(r => r.Code == "DepartmentManager").Select(r => r.Id).FirstAsync();
        }

        var resp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = empNum,
            fullNameAr = "موظف اختبار الذرية",
            jobTitleAr = "مدير",
            departmentId = deptId,
            username = uname,
            initialPassword = Phase5ApiWebAppFactory.SeedPassword,
            roleTemplateId = roleId,
            rlsScopeLevel = (byte)RlsScopeLevel.Department,
            maxClearanceLevel = (byte)SecrecyLevel.Public,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            isSigningEnabled = true,
            signingAuthorityLevel = (byte)2,
            temporarySigningPin = "12"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using var checkScope = _factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        (await checkDb.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == uname)).Should().BeFalse();
        (await checkDb.Employees.IgnoreQueryFilters().AnyAsync(e => e.EmployeeNumber == empNum)).Should().BeFalse();
    }

    [Fact]
    public async Task VerifyQr_Rejects_Bad_Org_And_Logs_Audit_Entry_M6_S04()
    {
        using var scope = _factory.Services.CreateScope();
        var barcode = scope.ServiceProvider.GetRequiredService<IBarcodeGenerator>();
        var validPayload = barcode.GenerateSignedQrPayload("IN-1448-00001", 1448, DateTimeOffset.UtcNow);
        barcode.VerifySignedQrPayload(validPayload, out _, out _).Should().BeTrue();

        var badOrgPayload = validPayload.Replace("TARASOL", "OTHER-ORG");
        barcode.VerifySignedQrPayload(badOrgPayload, out _, out _).Should().BeFalse();

        var (chairClient, _) = await LoginAsync("chairman");
        var resp = await chairClient.PostAsJsonAsync("/api/reports/barcodes/verify-qr", new { payload = badOrgPayload });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("isValid").GetBoolean().Should().BeFalse();

        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        (await db.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == "QrVerificationFailed")).Should().BeTrue();
    }

    [Fact]
    public async Task Rpt10_Filters_By_RegistryNumbers_M6_B03()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var c1 = await (await chairClient.PostAsJsonAsync("/api/correspondences", new
        {
            direction = (byte)CorrespondenceDirection.Inbound,
            secrecyLevel = (byte)SecrecyLevel.Public,
            priority = (byte)PriorityLevel.Normal,
            subject = "معاملة اختبار كشف RPT-10 الأولى",
            sourceTypeAr = "جهة داخلية",
            ownerDepartmentId = chairSess.User.DepartmentId,
            classificationAr = "عام",
            needsReply = false
        })).Content.ReadFromJsonAsync<JsonElement>();
        var reg1 = c1.GetProperty("registryNumber").GetString()!;

        var rptResp = await chairClient.PostAsJsonAsync("/api/reports/RPT-10/generate?format=1", new
        {
            registryNumbers = new[] { reg1 }
        });
        rptResp.StatusCode.Should().Be(HttpStatusCode.OK, await rptResp.Content.ReadAsStringAsync());
        var bytes = await rptResp.Content.ReadAsByteArrayAsync();
        bytes.Length.Should().BeGreaterThan(1000);
        bytes[0].Should().Be(0x25);
        bytes[1].Should().Be(0x50);
    }

    [Fact]
    public async Task Rpt24_Docx_Includes_CustomLeftHeader_And_BrandingUpdate_Audits_Once_M6_B04_M8_B11()
    {
        var (chairClient, _) = await LoginAsync("chairman");
        var docxResp = await chairClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=4", new
        {
            letterSubjectAr = "اختبار Word الرسمي",
            letterBody = "نص الخطاب للتحقق من الترويسة اليسرى.",
            customLeftHeader = "REF-LEFT-TEST-2026"
        });
        docxResp.StatusCode.Should().Be(HttpStatusCode.OK, await docxResp.Content.ReadAsStringAsync());
        var docxBytes = await docxResp.Content.ReadAsByteArrayAsync();
        using (var ms = new MemoryStream(docxBytes))
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read))
        {
            var entry = zip.GetEntry("word/document.xml");
            entry.Should().NotBeNull();
            using var reader = new StreamReader(entry!.Open());
            var xml = await reader.ReadToEndAsync();
            xml.Should().Contain("REF-LEFT-TEST-2026");
        }

        var (adminClient, _) = await LoginAsync("admin.sys1", "AdminWeb");
        var beforeCount = 0;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            beforeCount = await db.AuditLogs.CountAsync(a => a.EntityName == "AuthorityBranding");
        }

        var brandResp = await adminClient.GetFromJsonAsync<JsonElement>("/api/admin/config/branding");
        var putBrand = await adminClient.PutAsJsonAsync("/api/admin/config/branding", new
        {
            countryHeaderLine1 = brandResp.GetProperty("countryHeaderLine1").GetString(),
            authorityNameAr = brandResp.GetProperty("authorityNameAr").GetString(),
            authorityShortNameAr = brandResp.GetProperty("authorityShortNameAr").GetString(),
            subUnitHeaderAr = "وحدة تدقيق التكرار " + Guid.NewGuid().ToString("N")[..4],
            leftHeaderTemplateAr = brandResp.GetProperty("leftHeaderTemplateAr").GetString(),
            footerAddressLineAr = brandResp.GetProperty("footerAddressLineAr").GetString(),
            footerContactLineAr = brandResp.GetProperty("footerContactLineAr").GetString(),
            watermarkPatternTemplate = brandResp.GetProperty("watermarkPatternTemplate").GetString(),
            primaryColorHex = brandResp.GetProperty("primaryColorHex").GetString(),
            deepColorHex = brandResp.GetProperty("deepColorHex").GetString(),
            accentGoldHex = brandResp.GetProperty("accentGoldHex").GetString(),
            showEmblemInLetterhead = true,
            showDividerLine = true
        });
        putBrand.StatusCode.Should().Be(HttpStatusCode.OK, await putBrand.Content.ReadAsStringAsync());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var afterCount = await db.AuditLogs.CountAsync(a => a.EntityName == "AuthorityBranding");
            (afterCount - beforeCount).Should().Be(1);
        }
    }
}
