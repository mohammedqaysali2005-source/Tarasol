using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Tarasol.Domain.Constants;
using Tarasol.Infrastructure.Security;

namespace Tarasol.Api.Hubs;

public sealed class SignalRConnectionRegistry
{
    private readonly ConcurrentDictionary<string, (Guid UserId, HubCallerContext Context)> _connections = new();

    public void Register(string connectionId, Guid userId, HubCallerContext context)
        => _connections[connectionId] = (userId, context);

    public void Unregister(string connectionId)
        => _connections.TryRemove(connectionId, out _);

    public void AbortUserConnections(Guid userId)
    {
        foreach (var kv in _connections)
        {
            if (kv.Value.UserId == userId)
            {
                try { kv.Value.Context.Abort(); } catch { /* ignore already-closed */ }
                _connections.TryRemove(kv.Key, out _);
            }
        }
    }
}

[Authorize]
public sealed class NotificationsHub : Hub
{
    private readonly SignalRConnectionRegistry _registry;

    public NotificationsHub(SignalRConnectionRegistry registry)
    {
        _registry = registry;
    }

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (user is not null)
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var deptId = user.FindFirstValue(TarasolClaimTypes.DepartmentId);
            var secId = user.FindFirstValue(TarasolClaimTypes.SectionId);
            var isAdminApp = string.Equals(user.FindFirstValue(TarasolClaimTypes.IsAdminApp), "true", StringComparison.OrdinalIgnoreCase);

            if (Guid.TryParse(userId, out var parsedUid))
            {
                _registry.Register(Context.ConnectionId, parsedUid, Context);
                await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
            }

            if (!string.IsNullOrWhiteSpace(deptId) && deptId != Guid.Empty.ToString())
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, $"dept:{deptId}");
            }

            if (!string.IsNullOrWhiteSpace(secId) && secId != Guid.Empty.ToString())
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, $"sec:{secId}");
            }

            if (isAdminApp && user.IsInRole(RoleCodes.ItSystemAdmin))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, "it-admins");
            }
        }

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _registry.Unregister(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
