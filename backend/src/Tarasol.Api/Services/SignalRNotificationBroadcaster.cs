using Microsoft.AspNetCore.SignalR;
using Tarasol.Api.Hubs;
using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Api.Services;

public sealed class SignalRNotificationBroadcaster : INotificationBroadcaster
{
    private readonly IHubContext<NotificationsHub> _hubContext;
    private readonly SignalRConnectionRegistry _registry;

    public SignalRNotificationBroadcaster(IHubContext<NotificationsHub> hubContext, SignalRConnectionRegistry registry)
    {
        _hubContext = hubContext;
        _registry = registry;
    }

    public async Task BroadcastToUserAsync(Guid userId, string eventName, object payload, CancellationToken cancellationToken = default)
    {
        await _hubContext.Clients.Group($"user:{userId}").SendAsync(eventName, payload, cancellationToken);
        if (string.Equals(eventName, "SessionRevoked", StringComparison.OrdinalIgnoreCase))
        {
            _registry.AbortUserConnections(userId);
        }
    }

    public Task BroadcastToDepartmentAsync(Guid departmentId, string eventName, object payload, CancellationToken cancellationToken = default)
        => _hubContext.Clients.Group($"dept:{departmentId}").SendAsync(eventName, payload, cancellationToken);

    public Task BroadcastToSectionAsync(Guid sectionId, string eventName, object payload, CancellationToken cancellationToken = default)
        => _hubContext.Clients.Group($"sec:{sectionId}").SendAsync(eventName, payload, cancellationToken);

    public Task BroadcastToItAdminsAsync(string eventName, object payload, CancellationToken cancellationToken = default)
        => _hubContext.Clients.Group("it-admins").SendAsync(eventName, payload, cancellationToken);

    public Task BroadcastToAllAsync(string eventName, object payload, CancellationToken cancellationToken = default)
        => _hubContext.Clients.All.SendAsync(eventName, payload, cancellationToken);
}
