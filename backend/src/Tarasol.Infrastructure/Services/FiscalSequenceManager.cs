using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Infrastructure.Services;

public sealed class FiscalSequenceManager : IFiscalSequenceManager
{
    private static readonly string[] SequenceTemplates =
    [
        "Seq_{0}_Inbound_General",
        "Seq_{0}_Inbound_Secret",
        "Seq_{0}_Outbound_General",
        "Seq_{0}_Outbound_Secret",
        "Seq_{0}_Internal_General",
        "Seq_{0}_Internal_Secret",
        "Seq_{0}_All_General",
        "Seq_{0}_All_Secret"
    ];

    private readonly string _connectionString;

    public FiscalSequenceManager(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";
    }

    public async Task EnsureYearSequencesAsync(short hijriYear, CancellationToken cancellationToken = default)
    {
        if (hijriYear is < 1400 or > 1600)
        {
            throw new DomainRuleException("BR-REG-YEAR", $"السنة الهجرية ({hijriYear}) خارج النطاق المسموح (1400..1600).");
        }

        var validatedYear = (int)hijriYear;
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        try
        {
            await using (var lockCmd = new SqlCommand("EXEC sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;", conn, (SqlTransaction)tx))
            {
                lockCmd.Parameters.AddWithValue("@res", $"Tarasol_FiscalSequences_{validatedYear}");
                await lockCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            foreach (var template in SequenceTemplates)
            {
                var seqName = string.Format(template, validatedYear);
                var ddl = $"""
                    IF OBJECT_ID(N'[core].[{seqName}]', N'SO') IS NULL
                    BEGIN
                        CREATE SEQUENCE [core].[{seqName}] AS INT START WITH 1 INCREMENT BY 1 NO CACHE;
                    END
                    """;
                await using var cmd = new SqlCommand(ddl, conn, (SqlTransaction)tx);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
