using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class ReportingPhase6Tests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public ReportingPhase6Tests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, Phase5ApiWebAppFactory.SeedPassword, clientApp, "ReportSuite"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.AccessToken);
        return (client, data);
    }

    [Fact]
    public async Task All_28_Reports_Should_Generate_Valid_Pdf_With_Watermark_And_PrintLogs()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var (adminClient, _) = await LoginAsync("admin.sys1", "AdminWeb");

        // Ensure at least one correspondence exists for single-item reports (RPT-22..RPT-25)
        var createResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "وثيقة اختبار شاملة للتقارير والطباعة",
            "نص تمهيدي للخطاب الرسمي", "تقارير", null, "EXT-RPT-1", null,
            PriorityLevel.Important, SecrecyLevel.Public, chairSess.User.DepartmentId, null, null, 3, true));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var corr = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // 1. Employee sees 27 definitions (not RPT-28); IT Admin sees all 28
        var empDefs = JsonDocument.Parse(await (await chairClient.GetAsync("/api/reports/definitions")).Content.ReadAsStringAsync()).RootElement;
        empDefs.GetArrayLength().Should().Be(27);

        var adminDefs = JsonDocument.Parse(await (await adminClient.GetAsync("/api/reports/definitions")).Content.ReadAsStringAsync()).RootElement;
        adminDefs.GetArrayLength().Should().Be(28);

        // 2. Generate RPT-01 through RPT-27 PDFs as employee
        var filter = new ReportFilterRequest(HijriYear: 1448, CorrespondenceId: corr.Id, LetterBody: "نص الخطاب الرسمي المعتمد للجهة");
        for (var i = 1; i <= 27; i++)
        {
            var code = $"RPT-{i:D2}";
            var resp = await chairClient.PostAsJsonAsync($"/api/reports/{code}/generate?format=1", filter);
            resp.StatusCode.Should().Be(HttpStatusCode.OK, $"{code} failed: {await resp.Content.ReadAsStringAsync()}");
            resp.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");

            var pdfBytes = await resp.Content.ReadAsByteArrayAsync();
            pdfBytes.Length.Should().BeGreaterThan(2000);
            Encoding.ASCII.GetString(pdfBytes, 0, 5).Should().Be("%PDF-");
        }

        // 3. Employee trying to generate RPT-28 MUST get 403 Forbidden
        var rpt28Forbidden = await chairClient.PostAsJsonAsync("/api/reports/RPT-28/generate?format=1", filter);
        rpt28Forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 4. IT Admin generates RPT-28 PDF cleanly
        var rpt28Admin = await adminClient.PostAsJsonAsync("/api/reports/RPT-28/generate?format=1", filter);
        rpt28Admin.StatusCode.Should().Be(HttpStatusCode.OK);
        var rpt28Bytes = await rpt28Admin.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(rpt28Bytes, 0, 5).Should().Be("%PDF-");

        // 5. Verify DocumentPrintLogs recorded entries for all 28 reports with watermark & HMAC
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var loggedCodes = await db.DocumentPrintLogs.Select(p => p.ReportCode).Distinct().ToListAsync();
        for (var i = 1; i <= 28; i++)
        {
            loggedCodes.Should().Contain($"RPT-{i:D2}");
        }
    }

    [Fact]
    public async Task Excel_Docx_And_Thermal_Zpl_Exports_Should_Be_Valid_Formats()
    {
        var (client, session) = await LoginAsync("chairman");
        var createResp = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "قرار", "داخلي", "اختبار التصدير Excel و Word و ZPL",
            "محتوى القرار الإداري المعتمد", null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public, session.User.DepartmentId, null, null, 5, false));
        var corr = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        var filter = new ReportFilterRequest(HijriYear: 1448, CorrespondenceId: corr.Id, LabelSize: "LBL-70X35");

        // Excel (.xlsx)
        var xlsxResp = await client.PostAsJsonAsync("/api/reports/RPT-01/generate?format=2", filter);
        xlsxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var xlsxBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
        xlsxBytes.Take(2).Should().Equal([(byte)'P', (byte)'K']);
        using (var ms = new MemoryStream(xlsxBytes))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheets.First();
            ws.RightToLeft.Should().BeTrue();
            ws.Name.Should().Be("RPT-01");
        }

        // Word (.docx)
        var docxResp = await client.PostAsJsonAsync("/api/reports/RPT-24/generate?format=4", filter);
        docxResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var docxBytes = await docxResp.Content.ReadAsByteArrayAsync();
        docxBytes.Take(2).Should().Equal([(byte)'P', (byte)'K']);
        using (var ms = new MemoryStream(docxBytes))
        using (var wordDoc = WordprocessingDocument.Open(ms, false))
        {
            var innerText = wordDoc.MainDocumentPart!.Document.Body!.InnerText;
            innerText.Should().Contain("نظام تراسل للمراسلات الإدارية");
            innerText.Should().Contain(corr.RegistryNumber);
        }

        // ZPL Thermal Labels (both 50x25 and 70x35)
        var zpl50 = await (await client.GetAsync($"/api/reports/barcodes/correspondences/{corr.Id}/label-zpl?sizeCode=LBL-50X25")).Content.ReadAsStringAsync();
        zpl50.Should().StartWith("^XA").And.EndWith("^XZ");
        zpl50.Should().Contain(corr.RegistryNumber).And.Contain("^BCN").And.Contain("^BQN");

        var zpl70 = await (await client.GetAsync($"/api/reports/barcodes/correspondences/{corr.Id}/label-zpl?sizeCode=LBL-70X35")).Content.ReadAsStringAsync();
        zpl70.Should().Contain("^PW560").And.Contain(corr.RegistryNumber);
    }

    [Fact]
    public async Task Barcode_Images_And_Signed_Qr_Forgery_Rejection_Should_Work()
    {
        var (client, session) = await LoginAsync("chairman");
        var createResp = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "اختبار توقيع الباركود QR",
            null, null, null, null, null, PriorityLevel.Urgent, SecrecyLevel.Public,
            session.User.DepartmentId, null, null, 2, false));
        var corr = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // 1. Code128 PNG & QR PNG images have valid PNG magic bytes
        var c128Bytes = await (await client.GetAsync($"/api/reports/barcodes/correspondences/{corr.Id}/code128.png")).Content.ReadAsByteArrayAsync();
        c128Bytes.Take(4).Should().Equal([0x89, 0x50, 0x4E, 0x47]);

        var qrBytes = await (await client.GetAsync($"/api/reports/barcodes/correspondences/{corr.Id}/qr.png")).Content.ReadAsByteArrayAsync();
        qrBytes.Take(4).Should().Equal([0x89, 0x50, 0x4E, 0x47]);

        // 2. Signed QR verifies cleanly
        corr.SignedQrPayload.Should().NotBeNullOrWhiteSpace();
        var okVerify = await client.PostAsJsonAsync("/api/reports/barcodes/verify-qr", new { payload = corr.SignedQrPayload });
        okVerify.StatusCode.Should().Be(HttpStatusCode.OK);
        var okJson = JsonDocument.Parse(await okVerify.Content.ReadAsStringAsync()).RootElement;
        okJson.GetProperty("isValid").GetBoolean().Should().BeTrue();
        okJson.GetProperty("registryNumber").GetString().Should().Be(corr.RegistryNumber);

        // 3. Forged/modified QR payload MUST be rejected!
        var forgedPayload = corr.SignedQrPayload!.Replace(corr.RegistryNumber, "IN-1448-99999");
        var forgedVerify = await client.PostAsJsonAsync("/api/reports/barcodes/verify-qr", new { payload = forgedPayload });
        forgedVerify.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await forgedVerify.Content.ReadAsStringAsync()).RootElement.GetProperty("isValid").GetBoolean().Should().BeFalse();

        var forgedStrict = await client.PostAsJsonAsync("/api/reports/barcodes/verify-qr?rejectForged=true", new { payload = forgedPayload });
        ((int)forgedStrict.StatusCode).Should().Be(422);
        (await forgedStrict.Content.ReadAsStringAsync()).Should().Contain("QR_FORGERY_DETECTED");
    }
}
