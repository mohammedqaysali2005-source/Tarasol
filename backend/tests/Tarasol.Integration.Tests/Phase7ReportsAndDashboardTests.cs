using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
public sealed class Phase7ReportsAndDashboardTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase7ReportsAndDashboardTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username)
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "DesktopWpf",
            deviceName = "Phase7Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task Phase7_Word_Export_Uses_Format4_ZplPreview_Does_Not_Pollute_PrintLogs_And_ZplSanitizes()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");

        var corrResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي", "اختبار المرحلة السابعة — التقارير",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 3, false));
        corrResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // M6-B01: format=4 is real DOCX (ZIP magic PK 0x50 0x4B), NOT ZPL!
        var docxResp = await chairClient.PostAsJsonAsync("/api/reports/RPT-24/generate?format=4", new { correspondenceId = corr.Id });
        docxResp.StatusCode.Should().Be(HttpStatusCode.OK, await docxResp.Content.ReadAsStringAsync());
        var docxBytes = await docxResp.Content.ReadAsByteArrayAsync();
        docxBytes.Take(2).Should().BeEquivalentTo(new byte[] { 0x50, 0x4B }, "Docx (format=4) must return a real ZIP/DOCX file, not ZPL");

        // M6-S05: GET label-zpl WITHOUT recordPrint=true must NOT insert a fake print log row!
        int beforeCount;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            beforeCount = await db.DocumentPrintLogs.CountAsync(l => l.CorrespondenceId == corr.Id && l.OutputFormat == "ZPL");
        }

        var zplResp = await chairClient.GetAsync($"/api/reports/barcodes/correspondences/{corr.Id}/label-zpl?sizeCode=LBL-50X25");
        zplResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var zplText = await zplResp.Content.ReadAsStringAsync();
        zplText.Should().StartWith("^XA").And.EndWith("^XZ");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var afterCount = await db.DocumentPrintLogs.CountAsync(l => l.CorrespondenceId == corr.Id && l.OutputFormat == "ZPL");
            afterCount.Should().Be(beforeCount, "previewing ZPL must not pollute append-only DocumentPrintLogs");
        }

        // M6-S03: Built-in ZPL sanitizes date text against ^ and ~ injection
        using (var scope = _factory.Services.CreateScope())
        {
            var barcode = scope.ServiceProvider.GetRequiredService<IBarcodeGenerator>();
            var injected = barcode.RenderZplLabel(new ZplLabelRequest(
                "LBL-50X25", "IN-1", "موضوع", "1448^FS^FDINJECT", "2026~CC#", "QR", "الإدارة", null, "تراسل"));
            injected.Should().NotContain("^FDINJECT").And.NotContain("~CC");
        }
    }
}
