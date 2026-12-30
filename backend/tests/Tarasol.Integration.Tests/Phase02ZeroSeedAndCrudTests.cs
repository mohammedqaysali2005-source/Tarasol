using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class ZeroSeedWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string ZeroSeedConnStr = IntegrationTestDatabase.CreateConnectionString("ZeroSeed");

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolZeroVault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolZeroStaging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ZeroSeedConnStr);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_ZeroSeed_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Vault:RootPath", VaultRoot);
        builder.UseSetting("Vault:StagingRootPath", StagingRoot);
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(VaultRoot);
        Directory.CreateDirectory(StagingRoot);

        await IntegrationTestDatabase.DropDatabaseAsync(ZeroSeedConnStr);

        // CoreBootstrap ONLY (seedDemoData: false) -> true Zero-Seed install!
        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: false);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await IntegrationTestDatabase.DropDatabaseAsync(ZeroSeedConnStr);
        if (Directory.Exists(VaultRoot)) Directory.Delete(VaultRoot, true);
        if (Directory.Exists(StagingRoot)) Directory.Delete(StagingRoot, true);
    }
}

public sealed class Phase02ZeroSeedAndCrudTests : IClassFixture<ZeroSeedWebAppFactory>
{
    private readonly ZeroSeedWebAppFactory _factory;

    public Phase02ZeroSeedAndCrudTests(ZeroSeedWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ZeroSeed_SetupWizard_FullAdminCrud_Year1449Sequences_And_BulkExcelImport_Work_EndToEnd()
    {
        // 1. Exit Gate 02 #1: Verify clean CoreBootstrap state (zero organizational/demo records!)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            (await db.Departments.CountAsync()).Should().Be(0);
            (await db.Sections.CountAsync()).Should().Be(0);
            (await db.Employees.CountAsync()).Should().Be(0);
            (await db.Users.CountAsync()).Should().Be(0);
            (await db.ExternalEntities.CountAsync()).Should().Be(0);
            (await db.OfficialHolidays.CountAsync()).Should().Be(0);
            (await db.ReferenceLookupItems.CountAsync()).Should().Be(0);

            (await db.Permissions.CountAsync()).Should().Be(31);
            (await db.ReportDefinitions.CountAsync()).Should().Be(28);
            (await db.RoleTemplates.CountAsync()).Should().Be(1);
            (await db.FiscalHijriYears.CountAsync()).Should().Be(1);
        }

        var client = _factory.CreateClient();

        // 2. Setup Wizard status starts uninitialized
        var statusBefore = JsonDocument.Parse(await (await client.GetAsync("/api/setup/status")).Content.ReadAsStringAsync()).RootElement;
        statusBefore.GetProperty("isInitialized").GetBoolean().Should().BeFalse();

        // 3. Complete First-Run Setup Wizard
        var setupResp = await client.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "الجهة التجريبية — اختبار التأسيس",
            authorityShortNameAr = "تراسل",
            countryAr = "منظومة الإدارة الإلكترونية",
            departmentCode = "DEP-IT",
            departmentNameAr = "إدارة تقنية المعلومات",
            adminFullNameAr = "طارق الحرازي",
            adminEmployeeNumber = "EMP-0001",
            adminUsername = "admin.root",
            adminPassword = "Tarasol@Root2026!",
            installStarterTemplates = true
        });
        setupResp.StatusCode.Should().Be(HttpStatusCode.OK, await setupResp.Content.ReadAsStringAsync());

        // Second setup attempt MUST fail with 409 Conflict
        var duplicateSetup = await client.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "جهة أخرى",
            departmentNameAr = "إدارة",
            adminFullNameAr = "اسم",
            adminEmployeeNumber = "EMP-X",
            adminUsername = "hacker",
            adminPassword = "Tarasol@Root2026!"
        });
        duplicateSetup.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var statusAfter = JsonDocument.Parse(await (await client.GetAsync("/api/setup/status")).Content.ReadAsStringAsync()).RootElement;
        statusAfter.GetProperty("isInitialized").GetBoolean().Should().BeTrue();

        // 4. Sign in as newly onboarded IT Admin
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("admin.root", "Tarasol@Root2026!", "AdminWeb", "ZeroSeedQA"));
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginAuth = (await loginResp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginAuth.AccessToken);

        // 5. Hierarchical Departments + Circular Hierarchy check + Sections + Custom Role CRUD
        var dep1Resp = await client.PostAsJsonAsync("/api/admin/governance/departments", new { code = "DEP-GEN", nameAr = "الإدارة العامة للشؤون", parentDepartmentId = (Guid?)null, displayOrder = 2 });
        dep1Resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var dep1Id = JsonDocument.Parse(await dep1Resp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var dep2Resp = await client.PostAsJsonAsync("/api/admin/governance/departments", new { code = "DEP-SUB", nameAr = "إدارة فرعية", parentDepartmentId = dep1Id, displayOrder = 3 });
        dep2Resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var dep2Id = JsonDocument.Parse(await dep2Resp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        // Circular hierarchy check: setting dep1 parent = dep2 MUST return 422 BR-ORG-CYCLE
        var cycleResp = await client.PutAsJsonAsync($"/api/admin/governance/departments/{dep1Id}", new
        {
            nameAr = "الإدارة العامة للشؤون",
            parentDepartmentId = dep2Id,
            managerEmployeeId = (Guid?)null,
            displayOrder = 2,
            isActive = true
        });
        ((int)cycleResp.StatusCode).Should().Be(422);
        (await cycleResp.Content.ReadAsStringAsync()).Should().Contain("BR-ORG-CYCLE");

        // Create Custom Role & delete it; protect built-in ItSystemAdmin from delete
        var customRoleResp = await client.PostAsJsonAsync("/api/admin/roles", new
        {
            code = "CustomClerk",
            nameAr = "دور مخصص للمؤسسة",
            descriptionAr = "وصف الدور",
            defaultRlsScopeLevel = RlsScopeLevel.Department,
            defaultMaxClearance = SecrecyLevel.Restricted,
            isAdminAppRole = false
        });
        customRoleResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var customRoleId = JsonDocument.Parse(await customRoleResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        (await client.DeleteAsync($"/api/admin/roles/{customRoleId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Guid builtInAdminRoleId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            builtInAdminRoleId = await db.RoleTemplates.Where(r => r.Code == RoleCodes.ItSystemAdmin).Select(r => r.Id).FirstAsync();
        }
        ((int)(await client.DeleteAsync($"/api/admin/roles/{builtInAdminRoleId}")).StatusCode).Should().Be(422);

        // 6. Standalone Employee -> Link User -> BR-07 Archive Block
        var empResp = await client.PostAsJsonAsync("/api/admin/employees", new
        {
            employeeNumber = "EMP-7001",
            fullNameAr = "موظف مستقل أول",
            jobTitleAr = "أخصائي",
            departmentId = dep1Id
        });
        empResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var empId = JsonDocument.Parse(await empResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var rolesArr = JsonDocument.Parse(await (await client.GetAsync("/api/admin/roles")).Content.ReadAsStringAsync()).RootElement;
        var execRoleId = rolesArr.EnumerateArray().First(x => x.GetProperty("code").GetString() == RoleCodes.ExecutiveLeadership).GetProperty("id").GetGuid();

        // 7. Open Hijri Year 1449 -> Verify core.Seq_1449_IN_General & Seq_1449_Inbound_General exist -> Register Correspondence in 1449!
        var fyResp = await client.PostAsJsonAsync("/api/admin/config/fiscal-years", new
        {
            hijriYear = (short)1449,
            nameAr = "السنة الهجرية 1449 هـ",
            startDateGregorian = "2027-06-06",
            setAsActive = true
        });
        fyResp.StatusCode.Should().Be(HttpStatusCode.Created, await fyResp.Content.ReadAsStringAsync());

        await using (var conn = new SqlConnection(ZeroSeedWebAppFactory.ZeroSeedConnStr))
        {
            await conn.OpenAsync();
            await using var cmd1 = new SqlCommand("SELECT OBJECT_ID(N'[core].[Seq_1449_All_General]', N'SO');", conn);
            (await cmd1.ExecuteScalarAsync()).Should().NotBe(DBNull.Value);

            await using var cmd2 = new SqlCommand("SELECT OBJECT_ID(N'[core].[Seq_1449_Inbound_General]', N'SO');", conn);
            (await cmd2.ExecuteScalarAsync()).Should().NotBe(DBNull.Value);
        }

        // Link empId to an Executive user with 1449 access & create real correspondence in 1449
        var userResp = await client.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = "EMP-7001",
            fullNameAr = "موظف مستقل أول",
            jobTitleAr = "أخصائي",
            departmentId = dep1Id,
            username = "exec.1449",
            initialPassword = "Tarasol@User2026!",
            roleTemplateId = execRoleId,
            rlsScopeLevel = RlsScopeLevel.AuthorityWide,
            maxClearanceLevel = SecrecyLevel.TopSecret,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            allowedHijriYears = new short[] { 1449 },
            existingEmployeeId = empId
        });
        userResp.StatusCode.Should().Be(HttpStatusCode.Created, await userResp.Content.ReadAsStringAsync());
        var createdExecUserId = JsonDocument.Parse(await userResp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        // BR-07: Archiving employee while linked user is active MUST return 422 BR-07
        ((int)(await client.PostAsync($"/api/admin/employees/{empId}/archive", null)).StatusCode).Should().Be(422);

        // Log in as exec.1449 (force password change first, then create 1449 correspondence!)
        var empClient = _factory.CreateClient();
        var empLogin = await empClient.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("exec.1449", "Tarasol@User2026!", "DesktopWpf", "WPF"));
        var empAuth = (await empLogin.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        empClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", empAuth.AccessToken);
        (await empClient.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest("Tarasol@User2026!", "Tarasol@User2026#New"))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var corr1449Resp = await empClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "خارجي", "أول معاملة رسمية في السنة 1449",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public, dep1Id, null, null, 5, false));
        corr1449Resp.StatusCode.Should().Be(HttpStatusCode.Created, await corr1449Resp.Content.ReadAsStringAsync());
        var corr1449 = (await corr1449Resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        corr1449.RegistryNumber.Should().StartWith("IN-1449-");

        // 8. Exit Gate 02 #3: Bulk Import 20 Employees + 10 External Entities via real ClosedXML Excel files!
        byte[] orgXlsx;
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Import");
            for (var i = 1; i <= 20; i++)
            {
                ws.Cell(i + 1, 1).Value = "DEP-BULK";
                ws.Cell(i + 1, 2).Value = "إدارة الاستيراد الجماعي";
                ws.Cell(i + 1, 4).Value = "SEC-BULK-1";
                ws.Cell(i + 1, 5).Value = "قسم الاستيراد";
                ws.Cell(i + 1, 6).Value = $"EMP-B{i:D3}";
                ws.Cell(i + 1, 7).Value = $"موظف استيراد {i}";
                ws.Cell(i + 1, 8).Value = "باحث";
            }
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            orgXlsx = ms.ToArray();
        }

        using (var dryForm = new MultipartFormDataContent())
        {
            dryForm.Add(new ByteArrayContent(orgXlsx), "file", "org.xlsx");
            var dryResp = await client.PostAsync("/api/admin/import/organization?dryRun=true", dryForm);
            dryResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var dryJson = JsonDocument.Parse(await dryResp.Content.ReadAsStringAsync()).RootElement;
            dryJson.GetProperty("validRows").GetInt32().Should().Be(20);
            dryJson.GetProperty("committed").GetBoolean().Should().BeFalse();
        }

        using (var commitForm = new MultipartFormDataContent())
        {
            commitForm.Add(new ByteArrayContent(orgXlsx), "file", "org.xlsx");
            var commitResp = await client.PostAsync("/api/admin/import/organization?dryRun=false", commitForm);
            commitResp.StatusCode.Should().Be(HttpStatusCode.OK, await commitResp.Content.ReadAsStringAsync());
            var commitJson = JsonDocument.Parse(await commitResp.Content.ReadAsStringAsync()).RootElement;
            commitJson.GetProperty("committed").GetBoolean().Should().BeTrue();
            commitJson.GetProperty("createdEmployees").GetInt32().Should().Be(20);
        }

        byte[] extXlsx;
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Entities");
            for (var i = 1; i <= 10; i++)
            {
                ws.Cell(i + 1, 1).Value = $"EXT-B{i:D2}";
                ws.Cell(i + 1, 2).Value = $"جهة مستوردة رقم {i}";
                ws.Cell(i + 1, 3).Value = "هيئة حكومية";
            }
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            extXlsx = ms.ToArray();
        }

        using (var entForm = new MultipartFormDataContent())
        {
            entForm.Add(new ByteArrayContent(extXlsx), "file", "entities.xlsx");
            var entImport = await client.PostAsync("/api/admin/import/external-entities?dryRun=false", entForm);
            entImport.StatusCode.Should().Be(HttpStatusCode.OK);
            JsonDocument.Parse(await entImport.Content.ReadAsStringAsync()).RootElement
                .GetProperty("createdEntities").GetInt32().Should().Be(10);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            (await db.Employees.CountAsync(e => e.EmployeeNumber.StartsWith("EMP-B"))).Should().Be(20);
            (await db.ExternalEntities.CountAsync(e => e.Code.StartsWith("EXT-B"))).Should().Be(10);
            createdExecUserId.Should().NotBeEmpty();
        }
    }
}
