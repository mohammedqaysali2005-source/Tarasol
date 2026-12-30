using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

/// <summary>
/// Orchestrates unified SQL Server backup (CHECKSUM + RESTORE VERIFYONLY) paired with encrypted FileVault snapshot (3-2-1).
/// </summary>
public sealed class BackupRunnerService : IBackupRunnerService
{
    private readonly TarasolDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly IServerClock _clock;
    private readonly INotificationBroadcaster _broadcaster;
    private readonly ILogger<BackupRunnerService> _logger;

    public BackupRunnerService(
        TarasolDbContext db,
        IConfiguration configuration,
        IServerClock clock,
        INotificationBroadcaster broadcaster,
        ILogger<BackupRunnerService> logger)
    {
        _db = db;
        _configuration = configuration;
        _clock = clock;
        _broadcaster = broadcaster;
        _logger = logger;
    }

    public async Task<BackupRunSummary> RunUnifiedBackupAsync(
        string jobType,
        Guid? triggeredByUserId,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = NormalizeJobType(jobType);
        var backupRoot = _configuration["Backups:RootPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "AppData", "Backups");
        var vaultRoot = _configuration["Vault:RootPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault");

        Directory.CreateDirectory(backupRoot);
        Directory.CreateDirectory(vaultRoot);

        var stamp = _clock.UtcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss-fff");
        var runDir = Path.Combine(backupRoot, normalizedType, stamp);
        Directory.CreateDirectory(runDir);

        var dbBakPath = Path.Combine(runDir, $"TarasolDb-{normalizedType}-{stamp}.bak");
        var vaultZipPath = Path.Combine(runDir, $"FileVault-{normalizedType}-{stamp}.zip");

        var log = new BackupJobLog(_clock.UtcNow.UtcDateTime, normalizedType, runDir, triggeredByUserId);
        _db.BackupJobLogs.Add(log);
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            var connStr = _configuration.GetConnectionString("DefaultConnection")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";
            var csb = new SqlConnectionStringBuilder(connStr);
            var dbName = string.IsNullOrWhiteSpace(csb.InitialCatalog) ? "TarasolDb" : csb.InitialCatalog;

            var verifyPassed = await ExecuteSqlBackupAndVerifyAsync(connStr, dbName, normalizedType, dbBakPath, cancellationToken);
            CreateVaultSnapshotZip(vaultRoot, vaultZipPath);

            var dbBytes = File.Exists(dbBakPath) ? new FileInfo(dbBakPath).Length : 0L;
            var vaultBytes = File.Exists(vaultZipPath) ? new FileInfo(vaultZipPath).Length : 0L;
            var totalBytes = dbBytes + vaultBytes;

            var bakSha = File.Exists(dbBakPath)
                ? await ComputeFileSha256Async(dbBakPath, cancellationToken)
                : string.Empty;
            var vaultSha = File.Exists(vaultZipPath)
                ? await ComputeFileSha256Async(vaultZipPath, cancellationToken)
                : string.Empty;
            var sha = !string.IsNullOrEmpty(bakSha) ? bakSha : vaultSha;

            // M8-P01: emit backup-manifest.json compatible with restore-dr-verify.ps1 and prune expired local backups
            var manifestPath = Path.Combine(runDir, "backup-manifest.json");
            var manifestJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                jobType = normalizedType,
                timestampUtc = stamp,
                database = dbName,
                verifyOnlyPassed = verifyPassed,
                sqlBackupFile = dbBakPath,
                sqlBackupSha256 = bakSha,
                vaultArchiveFile = vaultZipPath,
                vaultArchiveSha256 = vaultSha
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(manifestPath, manifestJson, cancellationToken);

            var retentionDays = Math.Max(1, _configuration.GetValue<int?>("Backups:RetentionDays") ?? 30);
            var typeDir = Path.Combine(backupRoot, normalizedType);
            if (Directory.Exists(typeDir))
            {
                var cutoff = _clock.UtcNow.UtcDateTime.AddDays(-retentionDays);
                foreach (var oldDir in Directory.EnumerateDirectories(typeDir))
                {
                    if (!string.Equals(oldDir, runDir, StringComparison.OrdinalIgnoreCase) &&
                        Directory.GetCreationTimeUtc(oldDir) < cutoff)
                    {
                        try { Directory.Delete(oldDir, recursive: true); } catch { }
                    }
                }
            }

            log.CompleteSuccess(_clock.UtcNow.UtcDateTime, totalBytes, sha, verifyPassed);
            await _db.SaveChangesAsync(cancellationToken);

            return new BackupRunSummary(
                log.Id,
                normalizedType,
                true,
                verifyPassed,
                dbBakPath,
                vaultZipPath,
                totalBytes,
                null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unified backup {JobType} failed.", normalizedType);
            log.CompleteFailure(_clock.UtcNow.UtcDateTime, ex.Message);
            await _db.SaveChangesAsync(cancellationToken);

            await _broadcaster.BroadcastToItAdminsAsync(
                "SecurityAlert",
                new
                {
                    category = "BackupFailure",
                    jobType = normalizedType,
                    message = "فشل تنفيذ النسخة الاحتياطية الموحدة. يرجى مراجعة سجلات الخادم الداخلية.",
                    occurredAtUtc = _clock.UtcNow
                },
                cancellationToken);

            return new BackupRunSummary(
                log.Id,
                normalizedType,
                false,
                false,
                dbBakPath,
                vaultZipPath,
                0L,
                "فشل تنفيذ النسخة الاحتياطية الموحدة. يرجى مراجعة سجلات الخادم الداخلية.");
        }
    }

    private static async Task<bool> ExecuteSqlBackupAndVerifyAsync(
        string connectionString,
        string dbName,
        string jobType,
        string dbBakPath,
        CancellationToken cancellationToken)
    {
        var safeDbName = dbName.Replace("]", "]]");
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);

        var sql = jobType switch
        {
            "Log" => $"BACKUP LOG [{safeDbName}] TO DISK = @path WITH CHECKSUM, INIT",
            "Differential" => $"BACKUP DATABASE [{safeDbName}] TO DISK = @path WITH DIFFERENTIAL, CHECKSUM, INIT",
            _ => $"BACKUP DATABASE [{safeDbName}] TO DISK = @path WITH CHECKSUM, INIT"
        };

        await using (var cmd = new SqlCommand(sql, conn) { CommandTimeout = 300 })
        {
            cmd.Parameters.AddWithValue("@path", dbBakPath);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var verifyCmd = new SqlCommand("RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM", conn) { CommandTimeout = 300 })
        {
            verifyCmd.Parameters.AddWithValue("@path", dbBakPath);
            await verifyCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        return true;
    }

    private static void CreateVaultSnapshotZip(string vaultRoot, string vaultZipPath)
    {
        if (File.Exists(vaultZipPath))
        {
            File.Delete(vaultZipPath);
        }

        if (Directory.EnumerateFileSystemEntries(vaultRoot).Any())
        {
            ZipFile.CreateFromDirectory(vaultRoot, vaultZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            return;
        }

        using var fs = File.Create(vaultZipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        var marker = zip.CreateEntry(".vault-snapshot");
        using var writer = new StreamWriter(marker.Open());
        writer.Write("Tarasol FileVault empty snapshot marker");
    }

    private static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken ct)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string NormalizeJobType(string? jobType) =>
        (jobType?.Trim().ToUpperInvariant()) switch
        {
            "DIFF" or "DIFFERENTIAL" => "Differential",
            "LOG" => "Log",
            "OFFSITE" or "OFF-SITE" or "AIRGAPPED" => "Off-site",
            _ => "FULL"
        };
}
