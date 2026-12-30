using System.Reflection;
using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

public enum UpdateAvailabilityState
{
    UpToDate = 0,
    OptionalUpdateAvailable = 1,
    MandatoryUpdateRequired = 2,
    RollbackAvailable = 3,
    EngineNotInstalled = 4
}

public sealed record UpdateEvaluationResult(
    UpdateAvailabilityState State,
    string CurrentVersion,
    string TargetVersion,
    string ReleaseNotesAr,
    string UpdatesFeedUrl,
    bool AllowDowngrade,
    TimeSpan CheckInterval,
    string MessageAr)
{
    public bool HasActionableUpdate => State is
        UpdateAvailabilityState.OptionalUpdateAvailable or
        UpdateAvailabilityState.MandatoryUpdateRequired or
        UpdateAvailabilityState.RollbackAvailable;

    public bool IsMandatory => State == UpdateAvailabilityState.MandatoryUpdateRequired;
}

public interface IAppUpdateEngine
{
    bool IsInstalledByVelopack { get; }
    string CurrentVersion { get; }
    Task<(string? Version, string? ReleaseNotes)?> CheckAsync(string feedUrl, bool allowDowngrade, CancellationToken ct = default);
    Task DownloadAsync(string feedUrl, bool allowDowngrade, IProgress<int>? progress = null, CancellationToken ct = default);
    void ApplyAndRestart();
}

/// <summary>
/// Safe default engine used before Velopack NuGet / vpk packaging is attached on a connected build machine.
/// Keeps the policy API, Arabic UI, unsaved-work guard, and tests fully operational without broken package refs.
/// </summary>
public sealed class UnconfiguredVelopackEngine : IAppUpdateEngine
{
    public bool IsInstalledByVelopack => false;

    public string CurrentVersion
    {
        get
        {
            var ver = Assembly.GetEntryAssembly()?.GetName().Version
                      ?? typeof(UnconfiguredVelopackEngine).Assembly.GetName().Version
                      ?? new Version(2, 2, 0);
            return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public Task<(string? Version, string? ReleaseNotes)?> CheckAsync(string feedUrl, bool allowDowngrade, CancellationToken ct = default)
        => Task.FromResult<(string? Version, string? ReleaseNotes)?>(null);

    public Task DownloadAsync(string feedUrl, bool allowDowngrade, IProgress<int>? progress = null, CancellationToken ct = default)
        => throw new InvalidOperationException("محرّك التحديث Velopack غير مفعّل في هذا البناء بعد (يتطلب حزمة Velopack وأداة vpk).");

    public void ApplyAndRestart()
        => throw new InvalidOperationException("محرّك التحديث Velopack غير مفعّل في هذا البناء بعد.");
}

public static class UpdatePolicyEvaluator
{
    public static string ResolveFeedUrl(string apiBaseUrl, string? updatesPath)
    {
        var path = string.IsNullOrWhiteSpace(updatesPath) ? "/updates" : updatesPath.Trim();
        if (Uri.TryCreate(path, UriKind.Absolute, out var abs)
            && (abs.Scheme == Uri.UriSchemeHttps || abs.Scheme == Uri.UriSchemeHttp))
        {
            return abs.AbsoluteUri.TrimEnd('/');
        }

        var root = (apiBaseUrl ?? AppConfiguration.DefaultApiBaseUrl).Trim().TrimEnd('/');
        if (!path.StartsWith('/')) path = "/" + path;
        return $"{root}{path}";
    }

    public static Version ParseComparableVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new Version(0, 0, 0);
        var clean = raw.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        if (Version.TryParse(clean, out var parsed))
        {
            return new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        }
        return new Version(0, 0, 0);
    }

    public static UpdateEvaluationResult Evaluate(
        string currentVersionStr,
        ClientUpdatePolicyDto policy,
        string apiBaseUrl)
    {
        var current = ParseComparableVersion(currentVersionStr);
        var latest = ParseComparableVersion(policy.LatestVersion);
        var minSupported = ParseComparableVersion(policy.MinSupportedVersion);
        var feedUrl = ResolveFeedUrl(apiBaseUrl, policy.UpdatesPath);
        var interval = TimeSpan.FromMinutes(Math.Clamp(policy.UpdateCheckIntervalMinutes, 5, 1440));
        var notes = string.IsNullOrWhiteSpace(policy.ReleaseNotesAr)
            ? $"إصدار نظام تراسل رقم {policy.LatestVersion}."
            : policy.ReleaseNotesAr.Trim();

        if (policy.AllowDowngrade && latest > new Version(0, 0, 0) && latest < current)
        {
            return new UpdateEvaluationResult(
                UpdateAvailabilityState.RollbackAvailable,
                $"{current.Major}.{current.Minor}.{current.Build}",
                $"{latest.Major}.{latest.Minor}.{latest.Build}",
                notes,
                feedUrl,
                true,
                interval,
                $"تم تفعيل الرجوع إلى الإصدار المعتمد {policy.LatestVersion}.");
        }

        if (current < minSupported)
        {
            var target = latest >= minSupported ? latest : minSupported;
            return new UpdateEvaluationResult(
                UpdateAvailabilityState.MandatoryUpdateRequired,
                $"{current.Major}.{current.Minor}.{current.Build}",
                $"{target.Major}.{target.Minor}.{target.Build}",
                notes,
                feedUrl,
                policy.AllowDowngrade,
                interval,
                $"هذا الإصدار لم يعد مدعوماً. يلزم التحديث إلى الإصدار {target.Major}.{target.Minor}.{target.Build} للمتابعة.");
        }

        if (latest > current)
        {
            return new UpdateEvaluationResult(
                UpdateAvailabilityState.OptionalUpdateAvailable,
                $"{current.Major}.{current.Minor}.{current.Build}",
                $"{latest.Major}.{latest.Minor}.{latest.Build}",
                notes,
                feedUrl,
                policy.AllowDowngrade,
                interval,
                $"يتوفر إصدار جديد ({latest.Major}.{latest.Minor}.{latest.Build}) من نظام تراسل.");
        }

        return new UpdateEvaluationResult(
            UpdateAvailabilityState.UpToDate,
            $"{current.Major}.{current.Minor}.{current.Build}",
            $"{current.Major}.{current.Minor}.{current.Build}",
            string.Empty,
            feedUrl,
            policy.AllowDowngrade,
            interval,
            "التطبيق محدّث على أحدث إصدار معتمد.");
    }
}

public sealed class ClientUpdateCoordinator
{
    private readonly ITarasolApiClient _api;
    private readonly AppConfiguration _config;
    private readonly IAppUpdateEngine _engine;

    public UpdateEvaluationResult? CurrentResult { get; private set; }
    public bool IsDeferredThisSession { get; private set; }
    public bool IsUpdateEngineReady => _engine.IsInstalledByVelopack;
    public string CurrentVersion => _engine.CurrentVersion;

    public event EventHandler<UpdateEvaluationResult>? UpdateEvaluated;

    public ClientUpdateCoordinator(
        ITarasolApiClient api,
        AppConfiguration config,
        IAppUpdateEngine? engine = null)
    {
        _api = api;
        _config = config;
        _engine = engine ?? new UnconfiguredVelopackEngine();
    }

    public async Task<UpdateEvaluationResult?> CheckForUpdatesAsync(bool respectDeferral = true, CancellationToken ct = default)
    {
        var policy = await _api.GetClientUpdatePolicyAsync(ct);
        if (policy is null) return null;

        var eval = UpdatePolicyEvaluator.Evaluate(_engine.CurrentVersion, policy, _config.ApiBaseUrl);
        if (_engine.IsInstalledByVelopack)
        {
            (string? Version, string? ReleaseNotes)? feedHit = null;
            try
            {
                feedHit = await _engine.CheckAsync(eval.UpdatesFeedUrl, eval.AllowDowngrade, ct);
            }
            catch
            {
                // Preserve policy evaluation even if the static feed is temporarily unreachable
            }

            if (feedHit?.Version is not null)
            {
                var notes = !string.IsNullOrWhiteSpace(policy.ReleaseNotesAr)
                    ? policy.ReleaseNotesAr.Trim()
                    : (feedHit.Value.ReleaseNotes ?? string.Empty);

                if (!eval.HasActionableUpdate)
                {
                    eval = eval with
                    {
                        State = UpdateAvailabilityState.OptionalUpdateAvailable,
                        TargetVersion = feedHit.Value.Version,
                        ReleaseNotesAr = string.IsNullOrWhiteSpace(notes) ? $"إصدار نظام تراسل رقم {feedHit.Value.Version}." : notes,
                        MessageAr = $"يتوفر إصدار جديد ({feedHit.Value.Version}) من نظام تراسل."
                    };
                }
                else if (string.IsNullOrWhiteSpace(eval.ReleaseNotesAr) && !string.IsNullOrWhiteSpace(notes))
                {
                    eval = eval with { ReleaseNotesAr = notes };
                }
            }
        }

        CurrentResult = eval;
        if (!respectDeferral || eval.IsMandatory || !IsDeferredThisSession)
        {
            UpdateEvaluated?.Invoke(this, eval);
        }
        return eval;
    }

    public void DeferOptionalUpdate()
    {
        if (CurrentResult is { IsMandatory: false })
        {
            IsDeferredThisSession = true;
        }
    }

    public async Task DownloadAndApplyAsync(bool hasUnsavedWork, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (hasUnsavedWork)
        {
            throw new InvalidOperationException("لا يمكن إغلاق التطبيق للتحديث أثناء وجود عمل غير محفوظ. يرجى حفظ عملك أو تجاهله أولاً.");
        }
        if (CurrentResult is null || !CurrentResult.HasActionableUpdate)
        {
            return;
        }

        await _engine.DownloadAsync(CurrentResult.UpdatesFeedUrl, CurrentResult.AllowDowngrade, progress, ct);
        _engine.ApplyAndRestart();
    }
}
