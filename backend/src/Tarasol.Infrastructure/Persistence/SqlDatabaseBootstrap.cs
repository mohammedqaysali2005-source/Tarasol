using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Tarasol.Infrastructure.Persistence;

public static class SqlDatabaseBootstrap
{
    public static async Task EnsureDatabaseInitializedAsync(
        IServiceProvider serviceProvider,
        string? postMigrationSqlScriptPath = null,
        bool seedDemoData = false,
        CancellationToken cancellationToken = default)
    {
        var db = serviceProvider.GetRequiredService<TarasolDbContext>();
        var connStr = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("Connection string for TarasolDbContext is missing.");

        var csb = new SqlConnectionStringBuilder(connStr);
        var dbName = csb.InitialCatalog;
        if (string.IsNullOrWhiteSpace(dbName))
        {
            throw new InvalidOperationException("InitialCatalog / Database name must be specified.");
        }

        // 1. Ensure database exists with Arabic_100_CI_AS & RCSI
        var masterCsb = new SqlConnectionStringBuilder(connStr) { InitialCatalog = "master" };
        await using (var masterConn = new SqlConnection(masterCsb.ConnectionString))
        {
            await masterConn.OpenAsync(cancellationToken);
            var initSql = $"""
                IF DB_ID(N'{EscapeSqlIdentifier(dbName)}') IS NULL
                BEGIN
                    CREATE DATABASE [{dbName.Replace("]", "]]")}] COLLATE Arabic_100_CI_AS;
                END
                ALTER DATABASE [{dbName.Replace("]", "]]")}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
                ALTER DATABASE [{dbName.Replace("]", "]]")}] SET ALLOW_SNAPSHOT_ISOLATION ON;
                ALTER DATABASE [{dbName.Replace("]", "]]")}] SET RECOVERY FULL;
                """;
            await using var cmd = new SqlCommand(initSql, masterConn);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        SqlConnection.ClearAllPools();

        // Wait briefly until target DB accepts a pooled connection cleanly (avoids EF Exists() race)
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                await using var probe = new SqlConnection(connStr);
                await probe.OpenAsync(cancellationToken);
                break;
            }
            catch (SqlException) when (attempt < 9)
            {
                await Task.Delay(150, cancellationToken);
            }
        }

        // 2. Apply EF Core Migrations
        await db.Database.MigrateAsync(cancellationToken);

        // 3. Apply post-migration SQL objects (sequences, FTS conditional, DENY/triggers, views)
        var sqlContent = await LoadPostMigrationSqlAsync(postMigrationSqlScriptPath, cancellationToken);
        await using (var appConn = new SqlConnection(connStr))
        {
            await appConn.OpenAsync(cancellationToken);
            foreach (var batch in SplitGoBatches(sqlContent))
            {
                await using var cmd = new SqlCommand(batch, appConn);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        // 4. Run idempotent bootstrap seed (Core Bootstrap only in Production, or Demo Data when explicitly requested in Dev/Test)
        if (seedDemoData)
        {
            var demoSeeder = serviceProvider.GetRequiredService<DemoDataSeeder>();
            await demoSeeder.SeedDemoAsync(cancellationToken);
        }
        else
        {
            var coreSeeder = serviceProvider.GetRequiredService<TarasolDbSeeder>();
            await coreSeeder.SeedAsync(cancellationToken);
        }
    }

    private static async Task<string> LoadPostMigrationSqlAsync(string? explicitPath, CancellationToken ct)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            candidates.Add(explicitPath);
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "deploy", "sql", "01_audit_permissions_and_views.sql"));
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "deploy", "sql", "01_audit_permissions_and_views.sql")));
        candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "deploy", "sql", "01_audit_permissions_and_views.sql")));

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return await File.ReadAllTextAsync(path, ct);
            }
        }

        throw new FileNotFoundException("Could not locate 01_audit_permissions_and_views.sql for database initialization.");
    }

    private static IEnumerable<string> SplitGoBatches(string script)
    {
        var lines = script.Replace("\r\n", "\n").Split('\n');
        var current = new List<string>();

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (string.Equals(trimmed, "GO", StringComparison.OrdinalIgnoreCase))
            {
                var batch = string.Join(Environment.NewLine, current).Trim();
                current.Clear();
                if (!string.IsNullOrWhiteSpace(batch))
                {
                    yield return batch;
                }
                continue;
            }

            if (trimmed.StartsWith("USE [TarasolDb]", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            current.Add(rawLine);
        }

        var tail = string.Join(Environment.NewLine, current).Trim();
        if (!string.IsNullOrWhiteSpace(tail))
        {
            yield return tail;
        }
    }

    private static string EscapeSqlIdentifier(string value) => value.Replace("'", "''");
}
