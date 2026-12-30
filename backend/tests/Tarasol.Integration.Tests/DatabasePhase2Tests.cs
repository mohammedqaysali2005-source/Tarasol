using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Common;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[CollectionDefinition("SqlServerDatabase")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerDatabaseFixture>
{
}

public sealed class SqlServerDatabaseFixture : IAsyncLifetime
{
    public static readonly string TestConnectionString = IntegrationTestDatabase.CreateConnectionString("Database");

    public ServiceProvider Services { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,
                ["Seed:BootstrapPassword"] = "Tarasol@Test2026!"
            })
            .Build();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<IConfiguration>(config);
        serviceCollection.AddInfrastructureServices(config);
        Services = serviceCollection.BuildServiceProvider();

        // Clean recreate on fixture start so tests start from deterministic migrated state
        await IntegrationTestDatabase.DropDatabaseAsync(TestConnectionString);

        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: true);
    }

    public async Task DisposeAsync()
    {
        if (Services is not null)
        {
            await Services.DisposeAsync();
        }
        await IntegrationTestDatabase.DropDatabaseAsync(TestConnectionString);
    }
}

[Collection("SqlServerDatabase")]
public sealed class DatabasePhase2Tests
{
    private readonly SqlServerDatabaseFixture _fixture;

    public DatabasePhase2Tests(SqlServerDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Database_Should_Have_Arabic100_Collation_RCSI_And_All_7_Schemas()
    {
        using var scope = _fixture.Services.CreateScope();
        var dapper = scope.ServiceProvider.GetRequiredService<IDapperReadDbConnection>();

        var dbMeta = await dapper.QuerySingleOrDefaultAsync<(string CollationName, bool IsRcsi, string RecoveryModel)>(
            """
            SELECT collation_name AS CollationName,
                   is_read_committed_snapshot_on AS IsRcsi,
                   recovery_model_desc AS RecoveryModel
            FROM sys.databases
            WHERE name = DB_NAME();
            """);

        dbMeta.CollationName.Should().Be("Arabic_100_CI_AS");
        dbMeta.IsRcsi.Should().BeTrue();
        dbMeta.RecoveryModel.Should().Be("FULL");

        var schemas = await dapper.QueryAsync<string>(
            "SELECT name FROM sys.schemas WHERE name IN (N'iam', N'audit', N'core', N'dms', N'config', N'reports', N'ops')");
        schemas.Should().HaveCount(7);

        var tableCount = await dapper.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM sys.tables WHERE is_ms_shipped = 0 AND schema_id <> SCHEMA_ID(N'dbo')");
        tableCount.Should().Be(51);
    }

    [Fact]
    public async Task Seeder_Should_Populate_All_Initial_Data_Idempotently()
    {
        using var scope = _fixture.Services.CreateScope();
        var demoSeeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        // Re-running seed must be idempotent
        await demoSeeder.SeedDemoAsync();

        (await db.RoleTemplates.CountAsync()).Should().Be(6);
        (await db.Permissions.CountAsync()).Should().Be(31);
        (await db.Departments.CountAsync()).Should().Be(8);
        (await db.Sections.CountAsync()).Should().Be(16);
        (await db.FiscalHijriYears.CountAsync()).Should().Be(3);
        (await db.ReportDefinitions.CountAsync()).Should().Be(28);
        (await db.ExternalEntities.CountAsync()).Should().BeGreaterThanOrEqualTo(12);

        var adminUsers = await db.Users
            .Include(u => u.RoleTemplate)
            .Where(u => u.IsActive && u.RoleTemplate.Code == RoleCodes.ItSystemAdmin)
            .ToListAsync();
        adminUsers.Should().HaveCountGreaterThanOrEqualTo(2);

        var firstAdmin = adminUsers[0];
        hasher.VerifyPassword("Tarasol@Test2026!", firstAdmin.PasswordHash, firstAdmin.PasswordSalt).Should().BeTrue();
        hasher.VerifyPassword("WrongPass123!", firstAdmin.PasswordHash, firstAdmin.PasswordSalt).Should().BeFalse();

        var hasDemoWord = await db.ExternalEntities.AnyAsync(e => e.NameAr.Contains("التجريبية"));
        hasDemoWord.Should().BeFalse();
    }

    [Fact]
    public async Task AuditInterceptor_Should_Log_Create_And_Update_JsonDiffs()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();

        var ext = new ExternalEntity(
            $"EXT-T-{Guid.NewGuid():N}"[..16],
            "الجهة الاختبارية",
            "هيئة",
            "المنطقة الوسطى",
            nowUtc: DateTime.UtcNow);

        db.ExternalEntities.Add(ext);
        await db.SaveChangesAsync();

        ext.Update("الجهة المعدلة", "مؤسسة", "المنطقة الشرقية", null, null, null, true, DateTime.UtcNow, Guid.NewGuid());
        await db.SaveChangesAsync();

        var logs = await db.AuditLogs
            .Where(a => a.EntityName == nameof(ExternalEntity) && a.EntityId == ext.Id.ToString())
            .OrderBy(a => a.OccurredAtUtc)
            .ToListAsync();

        logs.Should().HaveCount(2);
        logs[0].ActionType.Should().Be("Create");
        logs[1].ActionType.Should().Be("Update");
        logs[1].OldValuesJson.Should().Contain("NameAr");
        logs[1].NewValuesJson.Should().Contain("NameAr");
    }

    [Fact]
    public async Task AuditTables_And_PrintLogs_Should_Enforce_AppendOnly_Immutability()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();

        db.LoginLogs.Add(new LoginLog(DateTime.UtcNow, "admin.sys1", null, "AdminWeb", "10.0.0.5", "WS-01", true));
        db.DocumentPrintLogs.Add(new DocumentPrintLog(DateTime.UtcNow, Guid.NewGuid(), "admin.sys1", "RPT-01", null, PrintType.ReportPdf, "PDF", "Watermark", "HMAC", 1, "APP-01"));
        await db.SaveChangesAsync();

        await using var conn = new SqlConnection(SqlServerDatabaseFixture.TestConnectionString);
        await conn.OpenAsync();

        // 1. Test DENY UPDATE & DELETE via TarasolAppUser
        var updateAuditAsAppUser = async () =>
        {
            await using var cmd = new SqlCommand(
                "EXECUTE AS USER = 'TarasolAppUser'; UPDATE [audit].[AuditLogs] SET [SummaryAr] = N'Tampered'; REVERT;", conn);
            await cmd.ExecuteNonQueryAsync();
        };
        await updateAuditAsAppUser.Should().ThrowAsync<SqlException>();

        var deleteLoginAsAppUser = async () =>
        {
            await using var cmd = new SqlCommand(
                "EXECUTE AS USER = 'TarasolAppUser'; DELETE FROM [audit].[LoginLogs]; REVERT;", conn);
            await cmd.ExecuteNonQueryAsync();
        };
        await deleteLoginAsAppUser.Should().ThrowAsync<SqlException>();

        var updatePrintLogAsAppUser = async () =>
        {
            await using var cmd = new SqlCommand(
                "EXECUTE AS USER = 'TarasolAppUser'; UPDATE [reports].[DocumentPrintLogs] SET [WatermarkText] = N'X'; REVERT;", conn);
            await cmd.ExecuteNonQueryAsync();
        };
        await updatePrintLogAsAppUser.Should().ThrowAsync<SqlException>();

        // 2. Test defense-in-depth trigger even as privileged owner
        var triggerBlocksUpdate = async () =>
        {
            await using var cmd = new SqlCommand("UPDATE [audit].[LoginLogs] SET [FailureReason] = N'Edited';", conn);
            await cmd.ExecuteNonQueryAsync();
        };
        await triggerBlocksUpdate.Should().ThrowAsync<SqlException>();
    }

    [Fact]
    public async Task ArabicNormalization_Should_Match_Hamza_And_TehMarbuta_In_SqlServer()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();

        var dept = await db.Departments.FirstAsync();
        var regNum = $"IN-1448-N{Random.Shared.Next(1000, 9999)}";
        var corr = new Correspondence(
            regNum,
            9001,
            1448,
            CorrespondenceDirection.Inbound,
            "مذكرة",
            "خارجي",
            "شأن التنسيق الإداري والمؤسسة العامة للخدمات",
            null,
            "تنسيق, متابعة",
            null,
            null,
            null,
            DateTime.UtcNow,
            "1448-01-15",
            PriorityLevel.Important,
            SecrecyLevel.Public,
            dept.Id,
            null,
            null,
            Guid.NewGuid(),
            null,
            null,
            false);

        db.Correspondences.Add(corr);
        await db.SaveChangesAsync();

        var searchTerm = ArabicTextNormalizer.Normalize("الاداري والموسسه");
        var matched = await db.Correspondences
            .Where(c => c.SubjectNormalized.Contains(searchTerm))
            .Select(c => c.RegistryNumber)
            .ToListAsync();

        matched.Should().Contain(regNum);
    }

    [Fact]
    public async Task SqlSequence_Should_Produce_Strictly_Unique_Numbers_Across_Concurrent_Connections()
    {
        var tasks = Enumerable.Range(0, 20).Select(async _ =>
        {
            await using var conn = new SqlConnection(SqlServerDatabaseFixture.TestConnectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("SELECT NEXT VALUE FOR [core].[Seq_1448_Inbound_General];", conn);
            var val = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(val);
        });

        var results = await Task.WhenAll(tasks);
        results.Should().OnlyHaveUniqueItems();
        results.Should().HaveCount(20);
    }

    [Fact]
    public async Task MakerChecker_SqlCheckConstraint_Should_Reject_SelfReview()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();

        var requesterId = Guid.NewGuid();
        var req = new GovernanceChangeRequest(
            $"CHG-{Random.Shared.Next(1000, 9999)}",
            ChangeRequestType.UserRoleChange,
            "User",
            requesterId.ToString(),
            requesterId,
            "{\"role\":\"ItSystemAdmin\"}",
            null,
            "اختبار قيد قاعدة البيانات",
            DateTime.UtcNow);

        db.GovernanceChangeRequests.Add(req);
        await db.SaveChangesAsync();

        var selfUpdate = async () =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [iam].[GovernanceChangeRequests] SET [ReviewedByUserId] = {requesterId}, [Status] = 2 WHERE [Id] = {req.Id};");
        };

        await selfUpdate.Should().ThrowAsync<SqlException>();
    }

    [Fact]
    public async Task Dapper_Reporting_Views_Should_Return_Persisted_Correspondence_Rows()
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var dapper = scope.ServiceProvider.GetRequiredService<IDapperReadDbConnection>();

        var dept = await db.Departments.FirstAsync();
        var regNum = $"OUT-1448-V{Random.Shared.Next(1000, 9999)}";
        var corr = new Correspondence(
            regNum, 9002, 1448, CorrespondenceDirection.Outbound,
            "خطاب", "داخلي", "تقرير المتابعة التنفيذية للأداء",
            null, null, null, null, null, DateTime.UtcNow, "1448-01-16",
            PriorityLevel.Urgent, SecrecyLevel.Public, dept.Id, null, null,
            Guid.NewGuid(), DateTime.UtcNow.AddDays(2), "1448-01-18", true);

        db.Correspondences.Add(corr);
        await db.SaveChangesAsync();

        var regRows = await dapper.QueryAsync<dynamic>(
            "SELECT RegistryNumber, OwnerDepartmentNameAr FROM [reports].[vw_CorrespondenceRegister] WHERE RegistryNumber = @Reg",
            new { Reg = regNum });
        regRows.Should().HaveCount(1);

        var slaRows = await dapper.QueryAsync<dynamic>(
            "SELECT RegistryNumber, IsOverdue FROM [reports].[vw_SlaComplianceMetrics] WHERE RegistryNumber = @Reg",
            new { Reg = regNum });
        slaRows.Should().HaveCount(1);
    }
}
