using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Live Velopack 1.2.x update engine operating strictly against the enterprise server's /updates feed
/// (HTTPS/HTTP on LAN, zero internet dependency). Uses standard Windows TLS trust.
/// </summary>
public sealed class VelopackUpdateEngine : IAppUpdateEngine
{
    private readonly AppConfiguration _config;
    private UpdateManager? _activeManager;
    private UpdateInfo? _pendingUpdate;
    private string? _activeFeedUrl;
    private bool _activeAllowDowngrade;

    public VelopackUpdateEngine(AppConfiguration config)
    {
        _config = config;
    }

    private UpdateManager CreateProbeManager()
    {
        var fallbackFeed = UpdatePolicyEvaluator.ResolveFeedUrl(_config.ApiBaseUrl, "/updates");
        return new UpdateManager(new SimpleWebSource(fallbackFeed));
    }

    private UpdateManager EnsureManager(string feedUrl, bool allowDowngrade)
    {
        var normalized = feedUrl.Trim().TrimEnd('/');
        if (_activeManager is null
            || !string.Equals(_activeFeedUrl, normalized, StringComparison.OrdinalIgnoreCase)
            || _activeAllowDowngrade != allowDowngrade)
        {
            _activeManager = new UpdateManager(
                new SimpleWebSource(normalized),
                new UpdateOptions { AllowVersionDowngrade = allowDowngrade });
            _activeFeedUrl = normalized;
            _activeAllowDowngrade = allowDowngrade;
            _pendingUpdate = null;
        }
        return _activeManager;
    }

    public bool IsInstalledByVelopack
    {
        get
        {
            try
            {
                return CreateProbeManager().IsInstalled;
            }
            catch
            {
                return false;
            }
        }
    }

    public string CurrentVersion
    {
        get
        {
            try
            {
                var mgr = CreateProbeManager();
                if (mgr.IsInstalled && mgr.CurrentVersion is not null)
                {
                    return mgr.CurrentVersion.ToString();
                }
            }
            catch
            {
                // Fall back to entry assembly version when running outside Velopack
            }

            var ver = Assembly.GetEntryAssembly()?.GetName().Version
                      ?? typeof(VelopackUpdateEngine).Assembly.GetName().Version
                      ?? new Version(2, 2, 0);
            return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public async Task<(string? Version, string? ReleaseNotes)?> CheckAsync(
        string feedUrl,
        bool allowDowngrade,
        CancellationToken ct = default)
    {
        var mgr = EnsureManager(feedUrl, allowDowngrade);
        if (!mgr.IsInstalled)
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        var info = await mgr.CheckForUpdatesAsync();
        _pendingUpdate = info;
        if (info?.TargetFullRelease is null)
        {
            return null;
        }

        return (info.TargetFullRelease.Version.ToString(), info.TargetFullRelease.NotesMarkdown);
    }

    public async Task DownloadAsync(
        string feedUrl,
        bool allowDowngrade,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var mgr = EnsureManager(feedUrl, allowDowngrade);
        if (!mgr.IsInstalled)
        {
            throw new InvalidOperationException("هذا التشغيل غير مثبّت عبر Velopack؛ ثبّت حزمة التطبيق الرسمية أولاً.");
        }

        if (_pendingUpdate is null)
        {
            _pendingUpdate = await mgr.CheckForUpdatesAsync();
        }
        if (_pendingUpdate?.TargetFullRelease is null)
        {
            throw new InvalidOperationException("لم يُعثر على حزمة تحديث متاحة في مسار التحديثات على الخادم.");
        }

        await mgr.DownloadUpdatesAsync(
            _pendingUpdate,
            percent => progress?.Report(Math.Clamp(percent, 0, 100)),
            ct);
    }

    public void ApplyAndRestart()
    {
        if (_activeManager is null || _pendingUpdate?.TargetFullRelease is null)
        {
            throw new InvalidOperationException("لا توجد حزمة تحديث منزّلة جاهزة للتطبيق.");
        }

        _activeManager.ApplyUpdatesAndRestart(_pendingUpdate.TargetFullRelease);
    }
}
