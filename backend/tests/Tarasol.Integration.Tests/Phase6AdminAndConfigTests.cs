using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase6AdminAndConfigTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase6AdminAndConfigTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> LoginAdminAsync()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "admin.sys1",
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "AdminWeb",
            deviceName = "Phase6Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }

    [Fact]
    public async Task Phase6_Departments_Include_Sections_FiscalYears_Include_Count_ChangeRequests_Include_Requester_And_RevokeChecksExistence()
    {
        var admin = await LoginAdminAsync();

        // M7-B01: GET /api/admin/governance/departments must include nested `sections` array!
        var deps = await admin.GetFromJsonAsync<JsonElement>("/api/admin/governance/departments");
        deps.GetArrayLength().Should().BeGreaterThan(0);
        deps[0].TryGetProperty("sections", out var secsProp).Should().BeTrue("M7-B01: sections must be returned with departments");
        secsProp.ValueKind.Should().Be(JsonValueKind.Array);

        // M8-B03: GET /api/admin/config/fiscal-years includes correspondenceCount
        var years = await admin.GetFromJsonAsync<JsonElement>("/api/admin/config/fiscal-years");
        years.GetArrayLength().Should().BeGreaterThan(0);
        years[0].TryGetProperty("correspondenceCount", out _).Should().BeTrue();

        // M7-B12: Change requests include requestedByNameAr
        var chgs = await admin.GetFromJsonAsync<JsonElement>("/api/admin/governance/change-requests");
        chgs.ValueKind.Should().Be(JsonValueKind.Array);
        if (chgs.GetArrayLength() > 0)
        {
            chgs[0].TryGetProperty("requestedByNameAr", out _).Should().BeTrue();
        }

        // M7-B16: RevokeSessions on non-existent user must return 404 (not silent 204)
        var missingRevoke = await admin.PostAsync($"/api/admin/users/{Guid.NewGuid()}/revoke-sessions", null);
        missingRevoke.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // M7-B08: Exported organization.xlsx header column 10 = كلمة المرور, column 11 = رمز الدور
        var xlsxBytes = await admin.GetByteArrayAsync("/api/admin/import/export/organization.xlsx");
        using var ms = new MemoryStream(xlsxBytes);
        using var wb = new ClosedXML.Excel.XLWorkbook(ms);
        var ws = wb.Worksheets.First();
        ws.Cell(1, 10).GetString().Should().Be("كلمة المرور");
        ws.Cell(1, 11).GetString().Should().Be("رمز الدور");
    }
}
