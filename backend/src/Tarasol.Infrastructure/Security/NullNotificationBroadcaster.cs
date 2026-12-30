using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Enums;

namespace Tarasol.Infrastructure.Security;

// Placeholder helper if no separate broadcaster is registered in non-API host (e.g. unit/db tests)
public sealed class NullNotificationBroadcaster : INotificationBroadcaster
{
    public Task BroadcastToUserAsync(Guid userId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task BroadcastToDepartmentAsync(Guid departmentId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task BroadcastToSectionAsync(Guid sectionId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task BroadcastToItAdminsAsync(string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
