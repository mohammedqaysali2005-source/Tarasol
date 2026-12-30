using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Workers;

public sealed class OutboxDispatcherWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxDispatcherWorker> _logger;

    public OutboxDispatcherWorker(IServiceScopeFactory scopeFactory, ILogger<OutboxDispatcherWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchPendingBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Error in OutboxDispatcherWorker cycle.");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    public async Task<int> DispatchPendingBatchAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IServerClock>();
        var broadcaster = scope.ServiceProvider.GetService<INotificationBroadcaster>();
        if (broadcaster is null)
        {
            return 0;
        }

        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.RetryCount < 10)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return 0;
        }

        var dispatched = 0;
        var utcNow = clock.UtcNow.UtcDateTime;

        foreach (var msg in pending)
        {
            try
            {
                using var doc = JsonDocument.Parse(msg.PayloadJson);
                var root = doc.RootElement;

                if (root.TryGetProperty("TargetUserId", out var uProp) && uProp.ValueKind == JsonValueKind.String && Guid.TryParse(uProp.GetString(), out var uid))
                {
                    await broadcaster.BroadcastToUserAsync(uid, msg.EventType, root.Clone(), cancellationToken);
                }

                if (root.TryGetProperty("TargetDepartmentId", out var dProp) && dProp.ValueKind == JsonValueKind.String && Guid.TryParse(dProp.GetString(), out var did))
                {
                    await broadcaster.BroadcastToDepartmentAsync(did, msg.EventType, root.Clone(), cancellationToken);
                }

                if (root.TryGetProperty("TargetSectionId", out var sProp) && sProp.ValueKind == JsonValueKind.String && Guid.TryParse(sProp.GetString(), out var sid))
                {
                    await broadcaster.BroadcastToSectionAsync(sid, msg.EventType, root.Clone(), cancellationToken);
                }

                if (msg.EventType is "SecurityAlert" or "SecurityTamperAlert" or "SecurityPinLockout" ||
                    (root.TryGetProperty("BroadcastToItAdmins", out var adminProp) && adminProp.ValueKind == JsonValueKind.True))
                {
                    var eventName = msg.EventType is "SecurityTamperAlert" or "SecurityPinLockout" ? "SecurityAlert" : msg.EventType;
                    await broadcaster.BroadcastToItAdminsAsync(eventName, root.Clone(), cancellationToken);
                }

                msg.MarkProcessed(utcNow);
                dispatched++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to dispatch outbox message {MessageId} ({EventType}), attempt {Attempt}.", msg.Id, msg.EventType, msg.RetryCount + 1);
                msg.RecordFailure(ex.Message);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return dispatched;
    }
}
