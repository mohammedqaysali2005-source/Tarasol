using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;

namespace Tarasol.Desktop.Wpf.Services;

public interface IRealtimeNotificationService : IDisposable, IAsyncDisposable
{
    bool IsConnected { get; }
    event EventHandler<string>? EventAlertReceived;
    event EventHandler? CountsRefreshRequested;
    event EventHandler? BrandingUpdatedReceived;

    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}

/// <summary>
/// Connects to /hubs/notifications via JWT Bearer token and emits live SignalR notifications & revocation signals.
/// </summary>
public sealed class RealtimeNotificationService : IRealtimeNotificationService
{
    private readonly AppConfiguration _config;
    private readonly ISessionContext _session;
    private HubConnection? _connection;

    public RealtimeNotificationService(AppConfiguration config, ISessionContext session)
    {
        _config = config;
        _session = session;
    }

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public event EventHandler<string>? EventAlertReceived;
    public event EventHandler? CountsRefreshRequested;
    public event EventHandler? BrandingUpdatedReceived;

    public async Task StartAsync(CancellationToken ct = default)
    {
        await StopAsync(ct);

        if (string.IsNullOrWhiteSpace(_session.AccessToken))
        {
            return;
        }

        _connection = new HubConnectionBuilder()
            .WithUrl($"{_config.ApiBaseUrl.TrimEnd('/')}/hubs/notifications", options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(_session.AccessToken);
            })
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)])
            .Build();

        _connection.On<object>("RoutingReceived", _ =>
        {
            EventAlertReceived?.Invoke(this, "وردتك إحالة معاملة جديدة");
            CountsRefreshRequested?.Invoke(this, EventArgs.Empty);
        });

        _connection.On<JsonElement>("ReplyPosted", payload =>
        {
            var sender = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("senderNameAr", out var sProp) ? sProp.GetString() : null;
            var reg = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("registryNumber", out var rProp) ? rProp.GetString() : null;
            var msgText = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("messageAr", out var mProp) ? mProp.GetString() : null;
            var alert = !string.IsNullOrWhiteSpace(sender)
                ? $"إشعار متابعة من {sender}{(string.IsNullOrWhiteSpace(reg) ? "" : $" ({reg})")}: {msgText}"
                : "تم إضافة رد أو إشعار متابعة على معاملة";
            EventAlertReceived?.Invoke(this, alert);
            CountsRefreshRequested?.Invoke(this, EventArgs.Empty);
        });

        _connection.On<object>("SlaWarning", _ =>
        {
            EventAlertReceived?.Invoke(this, "تنبيه اقتراب أو تجاوز مهلة SLA");
            CountsRefreshRequested?.Invoke(this, EventArgs.Empty);
        });

        _connection.On<object>("DocumentExpiring", _ =>
        {
            EventAlertReceived?.Invoke(this, "تنبيه وثيقة قريبة من انتهاء الصلاحية");
        });

        _connection.On<object>("InboxCountsChanged", _ =>
        {
            CountsRefreshRequested?.Invoke(this, EventArgs.Empty);
        });

        _connection.On<object>("SessionRevoked", _ =>
        {
            _session.TerminateSession("تم إنهاء جلستك عن بُعد من قِبل مسؤول النظام.");
        });

        _connection.On<object>("BrandingUpdated", _ =>
        {
            BrandingUpdatedReceived?.Invoke(this, EventArgs.Empty);
        });

        try
        {
            await _connection.StartAsync(ct);
        }
        catch
        {
            // AutomaticReconnect or subsequent user action can recover; UI shows live status badge
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_connection is not null)
        {
            try
            {
                await _connection.StopAsync(ct).ConfigureAwait(false);
                await _connection.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore disconnect errors on shutdown
            }
            finally
            {
                _connection = null;
            }
        }
    }

    public void Dispose()
    {
        if (_connection is null) return;
        try
        {
            Task.Run(() => StopAsync()).Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Ignore shutdown timeout errors
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}
