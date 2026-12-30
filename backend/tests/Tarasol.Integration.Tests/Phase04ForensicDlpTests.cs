using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using SkiaSharp;
using Tarasol.Api.Controllers;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class Phase04DlpWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string ConnStr = IntegrationTestDatabase.CreateConnectionString("Phase04");

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP04Vault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP04Staging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTesting");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnStr);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Phase04_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Security:QrHmacSecret", "Tarasol_Phase04_Qr_Hmac_Secret_Key_2026");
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

public sealed class Phase04ForensicDlpTests : IClassFixture<Phase04DlpWebAppFactory>
{
    private readonly Phase04DlpWebAppFactory _factory;

    public Phase04ForensicDlpTests(Phase04DlpWebAppFactory factory)
    {
        _factory = factory;
    }

    private sealed record SetupInitResult(string Username);
    private sealed record IdCodeResp(Guid Id, string Code);
    private sealed record IdNameResp(Guid Id, string NameAr);
    private sealed record AdminUserRow(Guid Id, string Username, string ForensicTraceCode);
    private sealed record UploadAttResp(Guid Id, string OriginalFileName, string Sha256Hash, long SizeBytes);

    [Fact]
    public async Task EndToEnd_ForensicTraceAttribution_OnTheFlyDlpStamping_VaultImmutability_And_Lookup_Should_Pass()
    {
        var adminClient = _factory.CreateClient();
        var officerClient = _factory.CreateClient();

        // 1. Bootstrap system cleanly
        var initResp = await adminClient.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "الجهة التجريبية للاختبار",
            authorityShortNameAr = "جهة-DLP",
            countryAr = "منظومة الإدارة الإلكترونية",
            departmentCode = "DEP-HQ",
            departmentNameAr = "الإدارة العامة للديوان",
            adminFullNameAr = "مدير أمن تقنية المعلومات",
            adminEmployeeNumber = "ADM-P04-01",
            adminUsername = "admin_p04",
            adminPassword = "AdminP04#Pass2026!",
            installStarterTemplates = true
        });
        initResp.StatusCode.Should().Be(HttpStatusCode.OK, await initResp.Content.ReadAsStringAsync());

        var adminLogin = await adminClient.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("admin_p04", "AdminP04#Pass2026!", "AdminWeb", "SOC-01"));
        adminLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminAuth = (await adminLogin.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);

        ForensicTraceCodeGenerator.IsValidFormat(adminAuth.User.ForensicTraceCode).Should().BeTrue();

        // 2. Create Operational User with all correspondence + report permissions
        var depts = await adminClient.GetFromJsonAsync<List<IdNameResp>>("/api/admin/governance/departments");
        var hqDeptId = depts!.First().Id;
        var allPerms = await adminClient.GetFromJsonAsync<List<IdCodeResp>>("/api/admin/roles/permissions");
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Inbox.Read", "Correspondence.Read", "Correspondence.Create", "Correspondence.Edit", "Reports.Read", "Reports.Export", "Directory.Read"
        };
        var permIds = allPerms!.Where(p => needed.Contains(p.Code)).Select(p => p.Id).ToArray();

        var roleResp = await adminClient.PostAsJsonAsync("/api/admin/roles", new
        {
            code = "ForensicTesterRole",
            nameAr = "مختص مراسلات",
            descriptionAr = "اختبار البصمة الجنائية",
            defaultRlsScopeLevel = 4,
            defaultMaxClearance = 4,
            isAdminAppRole = false,
            permissionIds = permIds
        });
        roleResp.StatusCode.Should().Be(HttpStatusCode.Created, await roleResp.Content.ReadAsStringAsync());
        var roleDto = (await roleResp.Content.ReadFromJsonAsync<IdCodeResp>())!;

        var userResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = "EMP-P04-77",
            fullNameAr = "سمير عبدالله المتسرب",
            jobTitleAr = "أخصائي ديوان",
            departmentId = hqDeptId,
            username = "officer_p04",
            initialPassword = "OfficerP04#Pass2026!",
            roleTemplateId = roleDto.Id,
            rlsScopeLevel = 4,
            maxClearanceLevel = 4,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            allowedHijriYears = new[] { (short)1448 }
        });
        userResp.StatusCode.Should().Be(HttpStatusCode.Created, await userResp.Content.ReadAsStringAsync());
        var createdOfficer = (await userResp.Content.ReadFromJsonAsync<AdminUserRow>())!;
        ForensicTraceCodeGenerator.IsValidFormat(createdOfficer.ForensicTraceCode).Should().BeTrue();
        createdOfficer.ForensicTraceCode.Should().NotBe(adminAuth.User.ForensicTraceCode);

        // 3. Login as Officer, change initial password, verify JWT claim 'forensic_code'
        var officerLogin = await officerClient.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("officer_p04", "OfficerP04#Pass2026!", "DesktopWpf", "PC-77"));
        officerLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var officerAuth = (await officerLogin.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        officerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", officerAuth.AccessToken);

        var chPwd = await officerClient.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest("OfficerP04#Pass2026!", "OfficerP04#Strong99!"));
        chPwd.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var relogin = await officerClient.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("officer_p04", "OfficerP04#Strong99!", "DesktopWpf", "PC-77"));
        var auth2 = (await relogin.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        officerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth2.AccessToken);

        var jwtToken = new JwtSecurityTokenHandler().ReadJwtToken(auth2.AccessToken);
        jwtToken.Claims.FirstOrDefault(c => c.Type == "forensic_code")?.Value.Should().Be(createdOfficer.ForensicTraceCode);
        auth2.User.ForensicTraceCode.Should().Be(createdOfficer.ForensicTraceCode);

        var officerCode = createdOfficer.ForensicTraceCode;

        // 4. Create Correspondence + Upload PDF and PNG attachments
        var corrResp = await officerClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "وثيقة حساسة لاختبار تسريب DLP",
            "نص وثيقة رسمية سرية", null, null, null, null, PriorityLevel.Important, SecrecyLevel.Restricted,
            auth2.User.DepartmentId, null, null, 3, false));
        corrResp.StatusCode.Should().Be(HttpStatusCode.Created, await corrResp.Content.ReadAsStringAsync());
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        var originalPdfBytes = BuildSamplePdfBytes("Tarasol Sample Original PDF Page 1", "Tarasol Sample Original PDF Page 2");
        var expectedPdfVaultSha = Convert.ToHexString(SHA256.HashData(originalPdfBytes));

        UploadAttResp uploadedPdf;
        using (var pdfForm = new MultipartFormDataContent())
        {
            using var content = new ByteArrayContent(originalPdfBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            pdfForm.Add(content, "file", "secret-deed.pdf");
            var upResp = await officerClient.PostAsync($"/api/attachments/correspondences/{corr.Id}?pageCount=2", pdfForm);
            upResp.StatusCode.Should().Be(HttpStatusCode.Created);
            uploadedPdf = (await upResp.Content.ReadFromJsonAsync<UploadAttResp>())!;
            uploadedPdf.Sha256Hash.Should().Be(expectedPdfVaultSha);
        }

        var originalPngBytes = BuildBlankWhitePng(640, 480);
        var expectedPngVaultSha = Convert.ToHexString(SHA256.HashData(originalPngBytes));

        UploadAttResp uploadedPng;
        using (var pngForm = new MultipartFormDataContent())
        {
            using var content = new ByteArrayContent(originalPngBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            pngForm.Add(content, "file", "site-plan.png");
            var upResp = await officerClient.PostAsync($"/api/attachments/correspondences/{corr.Id}?pageCount=1", pngForm);
            upResp.StatusCode.Should().Be(HttpStatusCode.Created);
            uploadedPng = (await upResp.Content.ReadFromJsonAsync<UploadAttResp>())!;
            uploadedPng.Sha256Hash.Should().Be(expectedPngVaultSha);
        }

        // 5. Download PDF Attachment on-the-fly -> must return stamped PDF + headers + NOT alter FileVault SHA-256
        var pdfDlResp = await officerClient.GetAsync($"/api/attachments/{uploadedPdf.Id}/download?mode=ViewRendered");
        pdfDlResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var pdfDlBytes = await pdfDlResp.Content.ReadAsByteArrayAsync();
        pdfDlBytes.Take(4).Should().Equal([(byte)'%', (byte)'P', (byte)'D', (byte)'F']);

        var pdfOrigHdr = pdfDlResp.Headers.GetValues("X-Tarasol-Original-Sha256").Single();
        var pdfDelivHdr = pdfDlResp.Headers.GetValues("X-Tarasol-Delivered-Sha256").Single();
        var pdfEvtHdr = pdfDlResp.Headers.GetValues("X-Tarasol-Trace-Event").Single();
        var pdfCodeHdr = pdfDlResp.Headers.GetValues("X-Tarasol-Forensic-Code").Single();

        pdfOrigHdr.Should().Be(expectedPdfVaultSha);
        pdfDelivHdr.Should().NotBe(expectedPdfVaultSha);
        pdfDelivHdr.Should().Be(Convert.ToHexString(SHA256.HashData(pdfDlBytes)));
        pdfEvtHdr.Should().StartWith("ACC-");
        pdfCodeHdr.Should().Be(officerCode);

        // Render stamped PDF to verify all 2 pages remain intact
        if (OperatingSystem.IsWindows())
        {
            PDFtoImage.Conversion.GetPageCount(pdfDlBytes).Should().Be(2);
        }

        // 6. Download PNG Attachment on-the-fly -> crop quarters must show watermark pixels & PNG tEXt metadata contains officerCode
        var pngDlResp = await officerClient.GetAsync($"/api/attachments/{uploadedPng.Id}/download?mode=DownloadStamped");
        pngDlResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var pngDlBytes = await pngDlResp.Content.ReadAsByteArrayAsync();

        var pngOrigHdr = pngDlResp.Headers.GetValues("X-Tarasol-Original-Sha256").Single();
        var pngDelivHdr = pngDlResp.Headers.GetValues("X-Tarasol-Delivered-Sha256").Single();
        var pngEvtHdr = pngDlResp.Headers.GetValues("X-Tarasol-Trace-Event").Single();
        pngOrigHdr.Should().Be(expectedPngVaultSha);
        pngDelivHdr.Should().Be(Convert.ToHexString(SHA256.HashData(pngDlBytes)));
        pngDelivHdr.Should().NotBe(expectedPngVaultSha);
        Encoding.UTF8.GetString(pngDlBytes).Should().Contain(officerCode);
        Encoding.UTF8.GetString(pngDlBytes).Should().Contain(pngEvtHdr);

        using (var stampedBitmap = SKBitmap.Decode(pngDlBytes))
        {
            stampedBitmap.Should().NotBeNull();
            stampedBitmap!.Width.Should().Be(640);
            stampedBitmap.Height.Should().Be(480);

            // Check all 4 quadrants contain at least some non-white watermark pixels (anti-crop grid)
            AssertQuadrantHasNonWhitePixels(stampedBitmap, 0, 0, 320, 240);
            AssertQuadrantHasNonWhitePixels(stampedBitmap, 320, 0, 640, 240);
            AssertQuadrantHasNonWhitePixels(stampedBitmap, 0, 240, 320, 480);
            AssertQuadrantHasNonWhitePixels(stampedBitmap, 320, 240, 640, 480);
        }

        // Verify original files inside FileVault remain 100% untouched via IFileVaultService integrity check
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var vault = scope.ServiceProvider.GetRequiredService<IFileVaultService>();
            var attRecPdf = await db.Attachments.AsNoTracking().FirstAsync(a => a.Id == uploadedPdf.Id);
            var attRecPng = await db.Attachments.AsNoTracking().FirstAsync(a => a.Id == uploadedPng.Id);
            attRecPdf.Sha256Hash.Should().Be(expectedPdfVaultSha);
            attRecPng.Sha256Hash.Should().Be(expectedPngVaultSha);

            await using var rawVaultPdf = await vault.OpenDecryptedStreamAsync(attRecPdf.StoredRelativePath, expectedPdfVaultSha, attRecPdf.Id, auth2.User.UserId);
            using var msPdf = new MemoryStream();
            await rawVaultPdf.CopyToAsync(msPdf);
            msPdf.ToArray().Should().Equal(originalPdfBytes);
        }

        // 7. Generate RPT-01 in PDF, Excel (.xlsx), Word (.docx), and RPT-24 Official Letter (clean vs watermarked)
        var rptFilter = new ReportFilterRequest(HijriYear: 1448);

        var rptPdf = await officerClient.PostAsJsonAsync("/api/reports/RPT-01/generate?format=1", rptFilter);
        rptPdf.StatusCode.Should().Be(HttpStatusCode.OK);
        var rptPdfBytes = await rptPdf.Content.ReadAsByteArrayAsync();
        Encoding.Latin1.GetString(rptPdfBytes).Should().Contain(officerCode);

        var rptXlsx = await officerClient.PostAsJsonAsync("/api/reports/RPT-01/generate?format=2", rptFilter);
        rptXlsx.StatusCode.Should().Be(HttpStatusCode.OK);
        var rptXlsxBytes = await rptXlsx.Content.ReadAsByteArrayAsync();
        using (var msXlsx = new MemoryStream(rptXlsxBytes))
        using (var wb = new XLWorkbook(msXlsx))
        {
            wb.Properties.Keywords.Should().Contain(officerCode);
            var dlpSheet = wb.Worksheet("_TRSL_DLP");
            dlpSheet.Visibility.Should().Be(XLWorksheetVisibility.VeryHidden);
            dlpSheet.Cell(1, 2).GetString().Should().Be(officerCode);
            dlpSheet.Cell(2, 2).GetString().Should().Be("officer_p04");
        }

        // M6-S02: RPT-01 has SupportsWord=false -> must reject Docx with 422 BR-RPT-FORMAT
        var unsupportedDocx = await officerClient.PostAsJsonAsync("/api/reports/RPT-01/generate?format=4", rptFilter);
        unsupportedDocx.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var rptDocx = await officerClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=4", rptFilter);
        rptDocx.StatusCode.Should().Be(HttpStatusCode.OK);
        var rptDocxBytes = await rptDocx.Content.ReadAsByteArrayAsync();
        using (var msDocx = new MemoryStream(rptDocxBytes))
        using (var wdoc = WordprocessingDocument.Open(msDocx, false))
        {
            wdoc.PackageProperties.Keywords.Should().Contain(officerCode);
            var customProps = wdoc.CustomFilePropertiesPart!.Properties.OuterXml;
            customProps.Should().Contain(officerCode);
            var hdrXml = wdoc.MainDocumentPart!.HeaderParts.First().Header.OuterXml;
            hdrXml.Should().Contain("PowerPlusWaterMarkObject");
            hdrXml.Should().Contain(officerCode);
        }

        var cleanLetterResp = await officerClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=1",
            new ReportFilterRequest(
                CorrespondenceId: corr.Id,
                RecipientTitleAr: "السيد المحترم",
                LetterSubjectAr: "خطاب رسمي نظيف للجهة الخارجية",
                LetterBody: "نص الخطاب المرسل للجهة الخارجية.",
                CleanOfficialDelivery: true));
        cleanLetterResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var cleanLetterBytes = await cleanLetterResp.Content.ReadAsByteArrayAsync();
        Encoding.Latin1.GetString(cleanLetterBytes).Should().Contain(officerCode);

        // 8. Admin DLP Policy update & Anonymous / Public sync + Forensic Lookup API
        var dlpPut = await adminClient.PutAsJsonAsync("/api/admin/config/dlp", new
        {
            watermarkMode = "TraceCodeAndName",
            gridTileOpacity = 0.21,
            watermarkGridDensity = "5x7"
        });
        dlpPut.StatusCode.Should().Be(HttpStatusCode.OK);

        var anonClient = _factory.CreateClient();
        var anonDlpResp = await anonClient.GetAsync("/api/directory/dlp-policy");
        anonDlpResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var dlpAuthed = await officerClient.GetFromJsonAsync<DlpWatermarkPolicyDto>("/api/directory/dlp-policy");
        dlpAuthed!.WatermarkMode.Should().Be("TraceCodeAndName");
        dlpAuthed.GridCols.Should().Be(5);
        dlpAuthed.GridRows.Should().Be(7);

        // Forensic lookup by User TraceCode
        var lookupByTrace = await adminClient.GetFromJsonAsync<AuditController.ForensicTraceReportDto>(
            $"/api/audit/forensic-trace?code={Uri.EscapeDataString(officerCode)}");
        lookupByTrace!.MatchedUser.Should().NotBeNull();
        lookupByTrace.MatchedUser!.Username.Should().Be("officer_p04");
        lookupByTrace.MatchedUser.ForensicTraceCode.Should().Be(officerCode);
        lookupByTrace.RecentAttachmentAccessLogs.Should().HaveCountGreaterThanOrEqualTo(2);
        lookupByTrace.RecentPrintLogs.Should().HaveCountGreaterThanOrEqualTo(4);

        // Forensic lookup by ACC-... EventCode & by Delivered SHA-256 must STILL resolve officer_p04!
        var lookupByEvt = await adminClient.GetFromJsonAsync<AuditController.ForensicTraceReportDto>(
            $"/api/audit/forensic-trace?code={Uri.EscapeDataString(pdfEvtHdr)}");
        lookupByEvt!.MatchedUser!.Username.Should().Be("officer_p04");

        var lookupBySha = await adminClient.GetFromJsonAsync<AuditController.ForensicTraceReportDto>(
            $"/api/audit/forensic-trace?code={Uri.EscapeDataString(pngDelivHdr)}");
        lookupBySha!.MatchedUser!.Username.Should().Be("officer_p04");

        // 9. Verify Append-Only SQL Immutability on audit.AttachmentAccessLogs (trigger rejects UPDATE/DELETE)
        await using var sqlConn = new SqlConnection(Phase04DlpWebAppFactory.ConnStr);
        await sqlConn.OpenAsync();
        await using var delCmd = new SqlCommand("DELETE FROM [audit].[AttachmentAccessLogs];", sqlConn);
        var act = async () => await delCmd.ExecuteNonQueryAsync();
        await act.Should().ThrowAsync<SqlException>().WithMessage("*AttachmentAccessLogs*");
    }

    private static byte[] BuildSamplePdfBytes(string line1, string line2)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        return Document.Create(c =>
        {
            c.Page(p => { p.Size(PageSizes.A4); p.Margin(40); p.Content().Text(line1).FontSize(18); });
            c.Page(p => { p.Size(PageSizes.A4); p.Margin(40); p.Content().Text(line2).FontSize(18); });
        }).GeneratePdf();
    }

    private static byte[] BuildBlankWhitePng(int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.White);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void AssertQuadrantHasNonWhitePixels(SKBitmap bmp, int x0, int y0, int x1, int y1)
    {
        var nonWhiteCount = 0;
        for (var y = y0; y < y1; y += 2)
        {
            for (var x = x0; x < x1; x += 2)
            {
                var px = bmp.GetPixel(x, y);
                if (px.Red < 245 || px.Green < 245 || px.Blue < 245)
                {
                    nonWhiteCount++;
                }
            }
        }
        nonWhiteCount.Should().BeGreaterThan(10, $"quadrant ({x0},{y0})-({x1},{y1}) must contain visible tiled DLP watermark marks");
    }
}
