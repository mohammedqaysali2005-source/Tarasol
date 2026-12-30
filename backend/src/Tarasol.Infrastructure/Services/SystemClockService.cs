using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Infrastructure.Services;

public sealed class SystemClockService : IServerClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
