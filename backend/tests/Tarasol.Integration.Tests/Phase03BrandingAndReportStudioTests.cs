using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class Phase03StudioWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string ConnStr = IntegrationTestDatabase.CreateConnectionString("Phase03");

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP03Vault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP03Staging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTesting");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnStr);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Phase03_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Security:QrHmacSecret", "Tarasol_Phase03_Qr_Hmac_Secret_Key_2026");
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

public sealed class Phase03BrandingAndReportStudioTests : IClassFixture<Phase03StudioWebAppFactory>
{
    private readonly Phase03StudioWebAppFactory _factory;

    public Phase03BrandingAndReportStudioTests(Phase03StudioWebAppFactory factory)
    {
        _factory = factory;
    }

    private sealed record SetupInitResult(string? Username);
    private sealed record LoginUserResp(Guid UserId);
    private sealed record LoginResp(string AccessToken, LoginUserResp User);
    private sealed record IdCodeResp(Guid Id, string Code);
    private sealed record IdNameResp(Guid Id, string NameAr);

    [Fact]
    public async Task ExitGate03_Branding_LetterTemplates_StandaloneRpt24_CustomColumns_And_ActivitySeries()
    {
        using var anonClient = _factory.CreateClient();
        using var adminClient = _factory.CreateClient();
        using var staffClient = _factory.CreateClient();

        // 1. Setup Zero-Seed Tenant
        var initResp = await anonClient.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "الهيئة الوطنية الأولى للمستندات",
            authorityShortNameAr = "الوطنية",
            countryAr = "منظومة الإدارة الإلكترونية",
            logoBase64 = (string?)null,
            departmentCode = "HQ",
            departmentNameAr = "الديوان العام",
            adminFullNameAr = "مدير التقنية",
            adminEmployeeNumber = "EMP-0300",
            adminUsername = "it_p03",
            adminPassword = "Tarasol!P03Strong#2026",
            jobTitleAr = "مدير النظام",
            installStarterTemplates = false
        });
        initResp.StatusCode.Should().Be(HttpStatusCode.OK, await initResp.Content.ReadAsStringAsync());
        var initJson = await initResp.Content.ReadFromJsonAsync<SetupInitResult>();
        initJson!.Username.Should().Be("it_p03");

        var adminToken = await LoginAsync(adminClient, "it_p03", "Tarasol!P03Strong#2026", "AdminWeb");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 2. Exit Gate 03.1: Anonymous branding + Update branding + Upload custom PNG logo
        var initialBrand = await anonClient.GetFromJsonAsync<AuthorityBrandingDto>("/api/directory/branding");
        initialBrand!.AuthorityNameAr.Should().Be("الهيئة الوطنية الأولى للمستندات");

        var updateBrandResp = await adminClient.PutAsJsonAsync("/api/admin/config/branding", new UpdateAuthorityBrandingRequest(
            "منظومة الإدارة الإلكترونية",
            "المؤسسة التجريبية المحدّثة",
            "المؤسسة المحدثة",
            "ديوان الإدارة المعتمد",
            "الرقم: {{RegistryNumber}}\nالتاريخ: {{HijriDate}}\nالموافق: {{GregorianDate}}",
            "الشارع الرئيسي — المنطقة الشرقية",
            "info@updated-agency.ye",
            "{{AuthorityShortName}} | {{Username}} | {{ServerUtc}}",
            "#1E40AF",
            "#1E3A8A",
            "#D97706",
            true,
            true));
        updateBrandResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Upload test PNG logo
        var pngBytes = CreateSamplePngBytes();
        using var logoForm = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        logoForm.Add(fileContent, "file", "custom-logo.png");
        var uploadLogoResp = await adminClient.PostAsync("/api/admin/config/branding/logo", logoForm);
        uploadLogoResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedBrand = await uploadLogoResp.Content.ReadFromJsonAsync<AuthorityBrandingDto>();
        updatedBrand!.HasCustomLogo.Should().BeTrue();
        updatedBrand.AuthorityNameAr.Should().Be("المؤسسة التجريبية المحدّثة");

        // Anonymous clients (WPF Login & Admin Splash) immediately get updated branding & PNG logo bytes
        var publicLogoResp = await anonClient.GetAsync("/api/directory/branding/logo");
        publicLogoResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var servedLogo = await publicLogoResp.Content.ReadAsByteArrayAsync();
        servedLogo.Should().Equal(pngBytes);

        // 3. Create Employee role + Desk staff user with Dept/Year access so WPF endpoints can run
        var depts = await adminClient.GetFromJsonAsync<List<IdNameResp>>("/api/admin/governance/departments");
        var hqDeptId = depts!.First().Id;
        var allPerms = await adminClient.GetFromJsonAsync<List<IdCodeResp>>("/api/admin/roles/permissions");
        var wantedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Correspondence.Read",
            "Correspondence.Create",
            "Correspondence.Edit",
            "Reports.Read",
            "Reports.Export",
            "Inbox.Read",
            "Directory.Read"
        };
        var permissionIds = allPerms!.Where(p => wantedCodes.Contains(p.Code)).Select(p => p.Id).ToArray();
        permissionIds.Should().HaveCount(wantedCodes.Count);

        var createRole = await adminClient.PostAsJsonAsync("/api/admin/roles", new
        {
            code = "DeskOfficer",
            nameAr = "موظف ديوان",
            descriptionAr = "صلاحيات التشغيل والتقارير",
            defaultRlsScopeLevel = 4,
            defaultMaxClearance = 4,
            isAdminAppRole = false,
            permissionIds
        });
        createRole.StatusCode.Should().Be(HttpStatusCode.Created, await createRole.Content.ReadAsStringAsync());
        var roleDto = await createRole.Content.ReadFromJsonAsync<IdCodeResp>();

        var createStaff = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            username = "staff_p03",
            initialPassword = "Staff!P03Strong#2026",
            fullNameAr = "موظف الخطابات",
            jobTitleAr = "أخصائي ديوان",
            employeeNumber = "EMP-0301",
            departmentId = hqDeptId,
            roleTemplateId = roleDto!.Id,
            rlsScopeLevel = 3,
            maxClearanceLevel = 4,
            isAdminAppAllowed = false,
            excludeFromInboxes = false
        });
        createStaff.StatusCode.Should().Be(HttpStatusCode.Created, await createStaff.Content.ReadAsStringAsync());

        var staffToken = await LoginAsync(staffClient, "staff_p03", "Staff!P03Strong#2026", "DesktopWpf");
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);

        // Forced password change first
        (await staffClient.PostAsJsonAsync("/api/auth/change-password", new
        {
            currentPassword = "Staff!P03Strong#2026",
            newPassword = "Staff!P03Updated#2026"
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        staffToken = await LoginAsync(staffClient, "staff_p03", "Staff!P03Updated#2026", "DesktopWpf");
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);

        // 4. Exit Gate 03.2: Create LetterTemplate + LabelTemplate & generate standalone RPT-24 PDF/DOCX + ZPL
        var createTplResp = await adminClient.PostAsJsonAsync("/api/admin/config/letter-templates", new
        {
            code = "TPL-CUSTOM-03",
            nameAr = "خطاب اعتماد مخصّص",
            categoryAr = "صادر عام",
            bodyTemplate = "السادة / {{RecipientTitle}} المحترمين، بخصوص {{Subject}}.",
            footerText = "التذييل الابتدائي",
            defaultFooterText = "توقيع رئيس المؤسسة المحدّثة",
            showBarcodeByDefault = true,
            requiresOfficialSeal = true
        });
        createTplResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var createdTpl = await createTplResp.Content.ReadFromJsonAsync<JsonElement>();
        var tplId = createdTpl.GetProperty("id").GetGuid();

        var dirTemplates = await staffClient.GetFromJsonAsync<List<JsonElement>>("/api/directory/letter-templates");
        dirTemplates!.Any(t => t.GetProperty("id").GetGuid() == tplId).Should().BeTrue();

        // Create LabelTemplate with custom {{AuthorityShortName}}
        var createLblResp = await adminClient.PostAsJsonAsync("/api/admin/config/label-templates", new
        {
            code = "LBL-CUSTOM-80",
            nameAr = "ملصق مخصّص 80×40",
            widthMm = 80,
            heightMm = 40,
            dpi = 203,
            zplTemplate = "^XA^FD{{AuthorityShortName}}|{{RegistryNumber}}^FS^XZ",
            isDefault = false
        });
        createLblResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Export standalone RPT-24 (no CorrespondenceId!) as PDF & DOCX -> verify works on empty correspondences table!
        var standaloneFilter = new ReportFilterRequest(
            HijriYear: 1448,
            CorrespondenceId: null,
            LetterTemplateId: tplId,
            RecipientTitleAr: "السيد المدير العام المحترم",
            LetterSubjectAr: "مذكرة تعميم مستقلة",
            LetterBody: "نرفع لكم خطاب الاختبار الحر بترويسة المؤسسة الجديدة.",
            SignatureFooterAr: "مدير الديوان العام",
            ShowQrAndBarcode: false);

        var letterPdfResp = await staffClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=1", standaloneFilter);
        letterPdfResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var letterPdfBytes = await letterPdfResp.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(letterPdfBytes.Take(4).ToArray()).Should().Be("%PDF");

        var letterDocxResp = await staffClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=4", standaloneFilter);
        letterDocxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var letterDocxBytes = await letterDocxResp.Content.ReadAsByteArrayAsync();
        using (var ms = new MemoryStream(letterDocxBytes))
        using (var docx = WordprocessingDocument.Open(ms, false))
        {
            var docText = docx.MainDocumentPart!.Document.Body!.InnerText;
            docText.Should().Contain("المؤسسة التجريبية المحدّثة");
            docText.Should().Contain("السيد المدير العام المحترم");
            docText.Should().NotContain("نظام تراسل للمراسلات الإدارية");
        }

        // Verify RPT-23 ZPL uses custom label template & custom AuthorityShortNameAr
        var zplResp = await staffClient.PostAsJsonAsync("/api/reports/RPT-23/generate?format=3", new ReportFilterRequest(HijriYear: 1448, LabelSize: "LBL-CUSTOM-80"));
        zplResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var zplText = await zplResp.Content.ReadAsStringAsync();
        zplText.Should().Contain("المؤسسة المحدثة");

        // 5. Exit Gate 03.3: Customize RPT-01 columns + orientation + signOff blocks -> export XLSX & PDF
        var customCols = new List<ReportColumnConfigDto>
        {
            new("col_2", "عنوان الموضوع المعدّل", Visible: true, Order: 0, WidthWeight: 2.0f),
            new("col_0", "الرقم المرجعي", Visible: true, Order: 1, WidthWeight: 1.0f),
            new("col_1", "التصنيف المخفي", Visible: false, Order: 2, WidthWeight: 1.0f)
        };
        var signOffs = new List<ReportSignOffBlockDto>
        {
            new("أعده", "مسؤول الإحصاء"),
            new("يُعتمد", "المدير العام")
        };

        var customizeRpt = await adminClient.PutAsJsonAsync("/api/admin/config/reports/RPT-01", new
        {
            titleAr = "تقرير السجل المخصّص",
            descriptionAr = "وصف محدّث",
            pageOrientation = "Portrait",
            useAuthorityLetterhead = true,
            customSubtitleAr = "نسخة تجريبية مخصّصة",
            columnsConfigJson = JsonSerializer.Serialize(customCols),
            signOffBlocksJson = JsonSerializer.Serialize(signOffs),
            allowedRoleCodesJson = (string?)null,
            isActive = true
        });
        customizeRpt.StatusCode.Should().Be(HttpStatusCode.OK);

        var rpt01XlsxResp = await staffClient.PostAsJsonAsync("/api/reports/RPT-01/generate?format=2", new ReportFilterRequest(HijriYear: 1448));
        rpt01XlsxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var ms = new MemoryStream(await rpt01XlsxResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet("RPT-01");
            ws.Cell(3, 1).GetString().Should().Contain("المؤسسة التجريبية المحدّثة");
            ws.Cell(8, 1).GetString().Should().Be("عنوان الموضوع المعدّل");
            ws.Cell(8, 2).GetString().Should().Be("الرقم المرجعي");
            ws.Cell(8, 3).GetString().Should().BeEmpty(); // hidden column omitted
            ws.Cell(11, 1).GetString().Should().Be("أعده");
            ws.Cell(11, 3).GetString().Should().Be("يُعتمد");
        }

        // 6. Verify Dashboard real SQL activity-series & Ops real login-activity endpoints
        foreach (var period in new[] { "30D", "6M", "Year" })
        {
            var seriesResp = await staffClient.GetAsync($"/api/dashboard/activity-series?period={period}");
            seriesResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var seriesJson = await seriesResp.Content.ReadFromJsonAsync<JsonElement>();
            seriesJson.GetProperty("points").GetArrayLength().Should().BeGreaterThan(0);
        }

        var opsLoginResp = await adminClient.GetAsync("/api/ops/login-activity?days=7");
        opsLoginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginPoints = await opsLoginResp.Content.ReadFromJsonAsync<List<JsonElement>>();
        loginPoints!.Count.Should().Be(7);
        loginPoints.Sum(p => p.GetProperty("successCount").GetInt32()).Should().BeGreaterThanOrEqualTo(2);
    }

    private static async Task<string> LoginAsync(HttpClient client, string username, string password, string clientApp)
    {
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { username, password, clientApp });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadFromJsonAsync<LoginResp>();
        return body!.AccessToken;
    }

    private static byte[] CreateSamplePngBytes()
    {
        using var bmp = new SKBitmap(64, 64);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Navy);
        using var img = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return img.ToArray();
    }
}
