using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Tarasol.Integration.Tests;

internal static partial class IntegrationTestDatabase
{
    public static string CreateConnectionString(string purpose)
    {
        if (!PurposePattern().IsMatch(purpose))
        {
            throw new ArgumentException("Test database purpose must contain only ASCII letters and digits.", nameof(purpose));
        }

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = @"(localdb)\MSSQLLocalDB",
            InitialCatalog = $"TarasolTest_{purpose}_{Guid.NewGuid():N}",
            IntegratedSecurity = true,
            TrustServerCertificate = true
        };
        return builder.ConnectionString;
    }

    public static async Task DropDatabaseAsync(string connectionString)
    {
        var databaseName = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        if (!DatabaseNamePattern().IsMatch(databaseName))
        {
            throw new InvalidOperationException("Refusing to drop a database not created by the Tarasol integration-test fixture.");
        }

        var masterConnectionString = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;

        await using var connection = new SqlConnection(masterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF DB_ID(@databaseName) IS NOT NULL
            BEGIN
                DECLARE @dropSql NVARCHAR(MAX) =
                    N'ALTER DATABASE ' + QUOTENAME(@databaseName) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                    N'DROP DATABASE ' + QUOTENAME(@databaseName) + N';';
                EXEC sp_executesql @dropSql;
            END
            """;
        command.Parameters.Add(new SqlParameter("@databaseName", SqlDbType.NVarChar, 128) { Value = databaseName });
        await command.ExecuteNonQueryAsync();
    }

    [GeneratedRegex("^[A-Za-z0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PurposePattern();

    [GeneratedRegex("^TarasolTest_[A-Za-z0-9]+_[A-Fa-f0-9]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatabaseNamePattern();
}
