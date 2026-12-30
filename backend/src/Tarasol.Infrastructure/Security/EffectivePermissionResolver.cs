using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Security;

public sealed class EffectivePermissionResolver : IEffectivePermissionResolver
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;

    public EffectivePermissionResolver(TarasolDbContext db, IServerClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.Id, u.RoleTemplateId })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var roleGrants = await _db.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleTemplateId == user.RoleTemplateId && rp.IsGranted)
            .Select(rp => rp.Permission.Code)
            .ToListAsync(cancellationToken);

        var effective = new HashSet<string>(roleGrants, StringComparer.OrdinalIgnoreCase);

        var utcNow = _clock.UtcNow.UtcDateTime;
        var overrides = await _db.UserPermissionOverrides
            .AsNoTracking()
            .Where(o => o.UserId == userId && (o.ExpiresAtUtc == null || o.ExpiresAtUtc > utcNow))
            .Select(o => new { o.Permission.Code, o.IsGranted })
            .ToListAsync(cancellationToken);

        foreach (var ov in overrides)
        {
            if (ov.IsGranted)
            {
                effective.Add(ov.Code);
            }
            else
            {
                effective.Remove(ov.Code);
            }
        }

        return effective;
    }

    public async Task<bool> HasPermissionAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default)
    {
        var perms = await GetEffectivePermissionsAsync(userId, cancellationToken);
        return perms.Contains(permissionCode);
    }
}
