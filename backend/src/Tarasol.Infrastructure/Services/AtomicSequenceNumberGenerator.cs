using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

public sealed class AtomicSequenceNumberGenerator : ISequenceNumberGenerator
{
    private readonly TarasolDbContext _db;
    private readonly string _connectionString;

    public AtomicSequenceNumberGenerator(TarasolDbContext db, IConfiguration configuration)
    {
        _db = db;
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";
    }

    public async Task<(int SequenceNumber, string RegistryNumber)> NextRegistryNumberAsync(
        short hijriYear,
        CorrespondenceDirection direction,
        SecrecyLevel secrecyLevel,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await _db.FiscalHijriYears
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.HijriYear == hijriYear, cancellationToken)
            ?? throw new DomainRuleException("BR-FISCAL-YEAR-MISSING", $"السنة الهجرية ({hijriYear}) غير معرفة في النظام.");

        if (fiscalYear.IsClosed)
        {
            throw new DomainRuleException("BR-FISCAL-YEAR-CLOSED", $"السنة الهجرية ({hijriYear}) مغلقة ولا يمكن القيد عليها.");
        }

        var numberingMode = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Registry:NumberingMode")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);

        var isUnified = string.Equals(numberingMode?.Trim(), "Unified", StringComparison.OrdinalIgnoreCase);
        var dirName = isUnified
            ? "All"
            : direction switch
            {
                CorrespondenceDirection.Inbound => "Inbound",
                CorrespondenceDirection.Outbound => "Outbound",
                CorrespondenceDirection.Internal => "Internal",
                _ => throw new DomainRuleException("BR-REG-DIR", "نوع المراسلة غير مدعوم.")
            };

        var scopeName = secrecyLevel >= SecrecyLevel.Secret ? "Secret" : "General";
        var seqName = $"Seq_{hijriYear}_{dirName}_{scopeName}";
        var lockResource = $"Tarasol_{seqName}";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        try
        {
            // Acquire transaction app lock ONLY if sequence doesn't exist yet or to guard DDL race safely
            await using (var lockCmd = new SqlCommand("EXEC sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;", conn, (SqlTransaction)tx))
            {
                lockCmd.Parameters.AddWithValue("@res", lockResource);
                await lockCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            var ensureSeqSql = $"""
                IF NOT EXISTS (
                    SELECT 1 FROM sys.sequences sq
                    INNER JOIN sys.schemas sc ON sq.schema_id = sc.schema_id
                    WHERE sc.name = N'core' AND sq.name = N'{seqName}'
                )
                BEGIN
                    CREATE SEQUENCE [core].[{seqName}] AS INT START WITH 1 INCREMENT BY 1 NO CACHE;
                END
                """;
            await using (var ddlCmd = new SqlCommand(ensureSeqSql, conn, (SqlTransaction)tx))
            {
                await ddlCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            int nextVal;
            await using (var seqCmd = new SqlCommand($"SELECT NEXT VALUE FOR [core].[{seqName}];", conn, (SqlTransaction)tx))
            {
                nextVal = Convert.ToInt32(await seqCmd.ExecuteScalarAsync(cancellationToken));
            }

            await tx.CommitAsync(cancellationToken);

            var regNumber = RegistryNumber.Format(direction, hijriYear, nextVal, isSecretScope: scopeName == "Secret");
            return (nextVal, regNumber);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
