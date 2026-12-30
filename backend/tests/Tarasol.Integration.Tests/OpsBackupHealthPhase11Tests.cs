using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class OpsBackupHealthPhase11Tests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public OpsBackupHealthPhase11Tests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> LoginAsync(string username, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, Phase5ApiWebAppFactory.SeedPassword, clientApp, "OpsSuite"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.AccessToken);
        return client;
    }

    [Fact]
    public async Task UnifiedBackup_Executes_SqlBackup_RestoreVerifyOnly_And_VaultSnapshot()
    {
        var adminClient = await LoginAsync("admin.sys1", "AdminWeb");
        var empClient = await LoginAsync("chairman");

        // Regular employee must be blocked from triggering server backups
        var forbidden = await empClient.PostAsJsonAsync("/api/ops/backups/run", new { JobType = "FULL" });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var resp = await adminClient.PostAsJsonAsync("/api/ops/backups/run", new { JobType = "FULL" });
        var rawBody = await resp.Content.ReadAsStringAsync();
        resp.StatusCode.Should().Be(HttpStatusCode.OK, rawBody);

        var result = JsonSerializer.Deserialize<BackupRunSummary>(rawBody, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        result.Succeeded.Should().BeTrue();
        result.VerifyOnlyPassed.Should().BeTrue();
        File.Exists(result.DbBackupPath).Should().BeTrue();
        File.Exists(result.VaultSnapshotPath).Should().BeTrue();
        result.TotalSizeBytes.Should().BeGreaterThan(0);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var jobLog = await db.BackupJobLogs.FindAsync(result.BackupJobRunId);
        jobLog.Should().NotBeNull();
        jobLog!.VerifyOnlySucceeded.Should().BeTrue();
        jobLog.Status.Should().Be("Succeeded");
    }

    [Fact]
    public async Task Health_Endpoint_Reports_SqlServer_FileVault_And_80_90_Thresholds()
    {
        // Unauthenticated /health MUST NOT disclose physical vaultPath or detailed checks (M4-S05)
        // Note: Accept OK or ServiceUnavailable on live drive because dev machine free space may be <10%.
        var anonClient = _factory.CreateClient();
        var anonResp = await anonClient.GetAsync("/health");
        anonResp.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable);
        var anonText = await anonResp.Content.ReadAsStringAsync();
        anonText.Should().NotContain("vaultPath");
        JsonDocument.Parse(anonText).RootElement.TryGetProperty("checks", out _).Should().BeFalse();

        // Authenticated IT Admin sees full SQL Server + FileVault checks (still without physical vaultPath)
        var client = await LoginAsync("admin.sys1", "AdminWeb");
        var liveResp = await client.GetAsync("/health");
        var liveText = await liveResp.Content.ReadAsStringAsync();
        liveText.Should().NotContain("vaultPath");
        var liveJson = JsonDocument.Parse(liveText).RootElement;
        var checks = liveJson.GetProperty("checks");
        checks.TryGetProperty("sqlserver", out var sqlEntry).Should().BeTrue();
        sqlEntry.GetProperty("status").GetString().Should().Be("Healthy");
        checks.TryGetProperty("filevault", out _).Should().BeTrue();

        // Verify exact <80% Healthy, 80..89% Degraded, >=90% Unhealthy thresholds
        using var healthyFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vault:SimulatedUsedPercentOverride"] = "45"
                })));
        var healthyResp = await healthyFactory.CreateClient().GetAsync("/health");
        healthyResp.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await healthyResp.Content.ReadAsStringAsync()).RootElement
            .GetProperty("status").GetString().Should().Be("Healthy");

        using var degradedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vault:SimulatedUsedPercentOverride"] = "85"
                })));
        var degradedResp = await degradedFactory.CreateClient().GetAsync("/health");
        degradedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await degradedResp.Content.ReadAsStringAsync()).RootElement
            .GetProperty("status").GetString().Should().Be("Degraded");

        using var unhealthyFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vault:SimulatedUsedPercentOverride"] = "92"
                })));
        var unhealthyResp = await unhealthyFactory.CreateClient().GetAsync("/health");
        unhealthyResp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        JsonDocument.Parse(await unhealthyResp.Content.ReadAsStringAsync()).RootElement
            .GetProperty("status").GetString().Should().Be("Unhealthy");
    }

    [Fact]
    public void Deployment_Xml_Manifests_Are_WellFormed()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && (!Directory.Exists(Path.Combine(dir.FullName, "backend")) || !Directory.Exists(Path.Combine(dir.FullName, "frontend"))))
        {
            dir = dir.Parent;
        }
        dir.Should().NotBeNull("could not locate Tarasol root");
        var repoRoot = dir!.FullName;
        var xmlFiles = new[]
        {
            Path.Combine(repoRoot, "backend", "deploy", "iis", "web.config"),
            Path.Combine(repoRoot, "frontend", "packaging", "Tarasol.Desktop.Package", "Package.appxmanifest"),
            Path.Combine(repoRoot, "frontend", "packaging", "Tarasol.Desktop.appinstaller")
        };

        foreach (var path in xmlFiles)
        {
            File.Exists(path).Should().BeTrue($"{path} must exist");
            var doc = XDocument.Load(path);
            doc.Root.Should().NotBeNull();
        }
    }
}
