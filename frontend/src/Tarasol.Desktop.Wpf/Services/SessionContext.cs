using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

public interface ISessionContext
{
    string? AccessToken { get; }
    string? RefreshToken { get; }
    DateTimeOffset AccessTokenExpiresAtUtc { get; }
    CurrentUserProfileDto? CurrentUser { get; }
    bool IsAuthenticated { get; }
    bool MustChangePassword { get; }
    string ServerHijriDate { get; }
    short ActiveHijriYear { get; }
    DateTimeOffset CurrentServerLocalTime { get; }
    QueueCountsDto QueueCounts { get; }

    event EventHandler<string>? SessionTerminated;
    event EventHandler? MustChangePasswordDetected;
    event EventHandler? ProfileChanged;

    bool HasPermission(string permissionCode);
    void SetLoginSession(AuthLoginResponse response);
    void UpdateTokens(AuthLoginResponse response);
    void UpdateProfile(CurrentUserProfileDto profile);
    void SyncServerClock(DateTimeOffset serverUtcNow, string? hijriDate = null, short? activeHijriYear = null);
    void UpdateQueueCounts(QueueCountsDto counts);
    void NotifyMustChangePassword();
    void TerminateSession(string reasonAr);
    void Clear();
}

/// <summary>
/// Thread-safe client session store & Stopwatch-anchored server clock (isolated from Windows OS clock per BR-08).
/// </summary>
public sealed partial class SessionContext : ObservableObject, ISessionContext
{
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(3);
    private readonly object _clockLock = new();
    private readonly HashSet<string> _permissions = new(StringComparer.OrdinalIgnoreCase);

    private DateTimeOffset _anchorServerUtc = DateTimeOffset.UtcNow;
    private long _anchorTimestamp = Stopwatch.GetTimestamp();

    [ObservableProperty]
    private string? _accessToken;

    [ObservableProperty]
    private string? _refreshToken;

    [ObservableProperty]
    private DateTimeOffset _accessTokenExpiresAtUtc;

    [ObservableProperty]
    private CurrentUserProfileDto? _currentUser;

    [ObservableProperty]
    private string _serverHijriDate = "1448-01-01";

    [ObservableProperty]
    private short _activeHijriYear = 1448;

    [ObservableProperty]
    private QueueCountsDto _queueCounts = new(0, 0, 0, 0, 0, 0);

    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(AccessToken) && CurrentUser is not null;
    public bool MustChangePassword => CurrentUser?.MustChangePassword == true;

    public DateTimeOffset CurrentServerLocalTime
    {
        get
        {
            lock (_clockLock)
            {
                var elapsed = Stopwatch.GetElapsedTime(_anchorTimestamp);
                return (_anchorServerUtc + elapsed).ToOffset(LocalOffset);
            }
        }
    }

    public event EventHandler<string>? SessionTerminated;
    public event EventHandler? MustChangePasswordDetected;
    public event EventHandler? ProfileChanged;

    public bool HasPermission(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            return false;
        }
        lock (_permissions)
        {
            return _permissions.Contains(permissionCode);
        }
    }

    public void SetLoginSession(AuthLoginResponse response)
    {
        UpdateTokens(response);
        UpdateProfile(response.User);
    }

    public void UpdateTokens(AuthLoginResponse response)
    {
        AccessToken = response.AccessToken;
        RefreshToken = response.RefreshToken;
        AccessTokenExpiresAtUtc = response.AccessTokenExpiresAtUtc;
        if (response.User is not null)
        {
            SyncServerClock(response.User.ServerUtcNow, response.User.ServerHijriDate);
        }
    }

    public void UpdateProfile(CurrentUserProfileDto profile)
    {
        CurrentUser = profile;
        lock (_permissions)
        {
            _permissions.Clear();
            foreach (var p in profile.EffectivePermissions ?? [])
            {
                _permissions.Add(p);
            }
        }

        short? parsedYear = null;
        if (!string.IsNullOrWhiteSpace(profile.ServerHijriDate) &&
            profile.ServerHijriDate.Length >= 4 &&
            short.TryParse(profile.ServerHijriDate[..4], out var yr))
        {
            parsedYear = yr;
        }
        else if (profile.AllowedHijriYears.Count > 0)
        {
            parsedYear = profile.AllowedHijriYears.Max();
        }

        SyncServerClock(profile.ServerUtcNow, profile.ServerHijriDate, parsedYear);
        OnPropertyChanged(nameof(IsAuthenticated));
        OnPropertyChanged(nameof(MustChangePassword));
        ProfileChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SyncServerClock(DateTimeOffset serverUtcNow, string? hijriDate = null, short? activeHijriYear = null)
    {
        lock (_clockLock)
        {
            _anchorServerUtc = serverUtcNow.ToUniversalTime();
            _anchorTimestamp = Stopwatch.GetTimestamp();
        }

        if (!string.IsNullOrWhiteSpace(hijriDate))
        {
            ServerHijriDate = hijriDate;
        }
        if (activeHijriYear.HasValue && activeHijriYear.Value > 0)
        {
            ActiveHijriYear = activeHijriYear.Value;
        }
    }

    public void UpdateQueueCounts(QueueCountsDto counts)
    {
        QueueCounts = counts;
    }

    public void NotifyMustChangePassword()
    {
        MustChangePasswordDetected?.Invoke(this, EventArgs.Empty);
    }

    public void TerminateSession(string reasonAr)
    {
        Clear();
        SessionTerminated?.Invoke(this, reasonAr);
    }

    public void Clear()
    {
        AccessToken = null;
        RefreshToken = null;
        AccessTokenExpiresAtUtc = DateTimeOffset.MinValue;
        CurrentUser = null;
        QueueCounts = new QueueCountsDto(0, 0, 0, 0, 0, 0);
        lock (_permissions)
        {
            _permissions.Clear();
        }
        OnPropertyChanged(nameof(IsAuthenticated));
        OnPropertyChanged(nameof(MustChangePassword));
        ProfileChanged?.Invoke(this, EventArgs.Empty);
    }
}
