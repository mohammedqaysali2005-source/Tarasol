using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Tarasol.Api.Health;

/// <summary>
/// Checks encrypted FileVault storage capacity with 80% Degraded and 90% Unhealthy thresholds.
/// </summary>
public sealed class FileVaultHealthCheck : IHealthCheck
{
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly IServiceScopeFactory _scopeFactory;

    public FileVaultHealthCheck(IConfiguration configuration, IHostEnvironment environment, IServiceScopeFactory scopeFactory)
    {
        _configuration = configuration;
        _environment = environment;
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var vaultPath = _configuration["Vault:RootPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault");
        var stagingPath = _configuration["Vault:StagingRootPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "AppData", "Staging");

        double usedPercent;
        double freeGb;
        var vaultExists = Directory.Exists(vaultPath);
        var stagingExists = Directory.Exists(stagingPath);

        var simulatedUsed = !_environment.IsProduction()
            ? _configuration.GetValue<double?>("Vault:SimulatedUsedPercentOverride")
            : null;
        if (simulatedUsed.HasValue)
        {
            usedPercent = Math.Clamp(simulatedUsed.Value, 0, 100);
            freeGb = Math.Round(100.0 - usedPercent, 2);
        }
        else
        {
            var probePath = vaultExists ? Path.GetFullPath(vaultPath) : AppContext.BaseDirectory;
            var root = Path.GetPathRoot(probePath)!;
            var drive = new DriveInfo(root);
            usedPercent = drive.TotalSize > 0
                ? Math.Round((double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize * 100.0, 2)
                : 0;
            freeGb = Math.Round(drive.AvailableFreeSpace / (1024.0 * 1024 * 1024), 2);
        }

        var data = new Dictionary<string, object>
        {
            ["usedPercent"] = usedPercent,
            ["freeGb"] = freeGb,
            ["vaultExists"] = vaultExists,
            ["stagingExists"] = stagingExists
        };

        double warnThreshold = 80.0;
        double critThreshold = 90.0;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetService<Tarasol.Infrastructure.Persistence.TarasolDbContext>();
            if (db is not null)
            {
                var rawThresholds = db.SystemSettings
                    .Where(s => s.Key == "Ops.DiskWarningPercent" || s.Key == "Ops.DiskCriticalPercent")
                    .Select(s => new { s.Key, s.Value })
                    .ToList();
                foreach (var t in rawThresholds)
                {
                    if (double.TryParse(t.Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                    {
                        if (t.Key == "Ops.DiskWarningPercent") warnThreshold = Math.Clamp(parsed, 10.0, 99.0);
                        if (t.Key == "Ops.DiskCriticalPercent") critThreshold = Math.Clamp(parsed, Math.Max(warnThreshold + 1.0, 20.0), 99.9);
                    }
                }
            }
        }
        catch
        {
            // Fall back to default 80/90% thresholds if DB is temporarily unavailable during health probe.
        }

        if (!vaultExists && !simulatedUsed.HasValue)
        {
            return HealthCheckResult.Unhealthy(
                "مجلد مخزن الملفات المشفّر غير موجود.",
                data: data);
        }

        if (usedPercent >= critThreshold)
        {
            return HealthCheckResult.Unhealthy(
                $"سعة مخزن الملفات المشفّر حرجة ({usedPercent}% >= {critThreshold}%).",
                data: data);
        }

        if (usedPercent >= warnThreshold)
        {
            return HealthCheckResult.Degraded(
                $"تحذير: مساحة مخزن الملفات تجاوزت {usedPercent}% (العتبة التحذيرية {warnThreshold}%).",
                data: data);
        }

        return await Task.FromResult(HealthCheckResult.Healthy(
            $"مخزن الملفات سليم ({usedPercent}% مستخدم، {freeGb} GB متاح).",
            data: data));
    }

    public static Task WriteJsonHealthResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var isItAdmin = context.User.Identity?.IsAuthenticated == true &&
                        context.User.IsInRole(Domain.Constants.RoleCodes.ItSystemAdmin) &&
                        string.Equals(context.User.FindFirst("is_admin_app")?.Value, "true", StringComparison.OrdinalIgnoreCase);

        object payload = isItAdmin
            ? new
            {
                status = report.Status.ToString(),
                totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                serverUtcNow = DateTimeOffset.UtcNow,
                checks = report.Entries.ToDictionary(
                    e => e.Key,
                    e => new
                    {
                        status = e.Value.Status.ToString(),
                        description = e.Value.Description,
                        durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                        data = e.Value.Data
                    })
            }
            : new
            {
                status = report.Status.ToString(),
                serverUtcNow = DateTimeOffset.UtcNow
            };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
