using System.IO;
using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class ClientUpdateAndPersistenceTests
{
    [Fact]
    public void AppConfiguration_PrefersPersistentClientSettings_OverLegacyAppSettings_AndMigratesLegacy()
    {
        string? migrated = null;
        var resolvedLegacy = AppConfiguration.Resolve(
            _ => null,
            () => null,
            () => null,
            () => "{\"ApiBaseUrl\":\"https://legacy.tarasol.local/\"}",
            url => migrated = url);

        resolvedLegacy.ApiBaseUrl.Should().Be("https://legacy.tarasol.local");
        migrated.Should().Be("https://legacy.tarasol.local");

        var resolvedPersistent = AppConfiguration.Resolve(
            _ => null,
            () => null,
            () => "{\"ApiBaseUrl\":\"https://persistent.tarasol.local\"}",
            () => "{\"ApiBaseUrl\":\"https://legacy.tarasol.local\"}");

        resolvedPersistent.ApiBaseUrl.Should().Be("https://persistent.tarasol.local");
    }

    [Fact]
    public void AppConfiguration_SaveAndRead_PersistsInCustomPath()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"tarasol-cfg-{Guid.NewGuid():N}", "client-settings.json");
        try
        {
            AppConfiguration.SaveApiBaseUrl("https://192.168.10.50:8443/", tmp);
            var json = File.ReadAllText(tmp);
            var resolved = AppConfiguration.Resolve(_ => null, () => null, () => json, () => null);
            resolved.ApiBaseUrl.Should().Be("https://192.168.10.50:8443");
        }
        finally
        {
            var dir = Path.GetDirectoryName(tmp);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void UpdatePolicyEvaluator_HandlesOptional_Mandatory_Rollback_And_UpToDate()
    {
        var optional = new ClientUpdatePolicyDto("2.3.0", "2.2.0", "تحسينات عامة", "/updates", 60, false, DateTimeOffset.UtcNow);
        var r1 = UpdatePolicyEvaluator.Evaluate("2.2.0", optional, "https://tarasol.local");
        r1.State.Should().Be(UpdateAvailabilityState.OptionalUpdateAvailable);
        r1.IsMandatory.Should().BeFalse();
        r1.UpdatesFeedUrl.Should().Be("https://tarasol.local/updates");

        var mandatory = optional with { MinSupportedVersion = "2.3.0" };
        var r2 = UpdatePolicyEvaluator.Evaluate("2.2.0", mandatory, "https://tarasol.local");
        r2.State.Should().Be(UpdateAvailabilityState.MandatoryUpdateRequired);
        r2.IsMandatory.Should().BeTrue();

        var rollback = new ClientUpdatePolicyDto("2.2.0", "2.2.0", "رجوع مؤقت", "/updates", 30, true, DateTimeOffset.UtcNow);
        var r3 = UpdatePolicyEvaluator.Evaluate("2.3.1", rollback, "https://tarasol.local");
        r3.State.Should().Be(UpdateAvailabilityState.RollbackAvailable);
        r3.AllowDowngrade.Should().BeTrue();

        var same = new ClientUpdatePolicyDto("2.2.0", "2.0.0", "", "/updates", 60, false, DateTimeOffset.UtcNow);
        var r4 = UpdatePolicyEvaluator.Evaluate("2.2.0", same, "https://tarasol.local");
        r4.State.Should().Be(UpdateAvailabilityState.UpToDate);
    }

    [Fact]
    public async Task ClientUpdateCoordinator_BlocksApplyWhenUnsavedWorkExists()
    {
        var api = Substitute.For<ITarasolApiClient>();
        api.GetClientUpdatePolicyAsync(Arg.Any<CancellationToken>())
            .Returns(new ClientUpdatePolicyDto("2.3.0", "2.3.0", "إصدار إلزامي", "/updates", 60, false, DateTimeOffset.UtcNow));

        var engine = Substitute.For<IAppUpdateEngine>();
        engine.IsInstalledByVelopack.Returns(true);
        engine.CurrentVersion.Returns("2.2.0");

        var coord = new ClientUpdateCoordinator(api, new AppConfiguration { ApiBaseUrl = "https://tarasol.local" }, engine);
        var eval = await coord.CheckForUpdatesAsync();
        eval!.IsMandatory.Should().BeTrue();

        var act = async () => await coord.DownloadAndApplyAsync(hasUnsavedWork: true);
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*عمل غير محفوظ*");
        engine.DidNotReceive().ApplyAndRestart();
    }
}
