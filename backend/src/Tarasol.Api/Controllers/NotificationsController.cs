using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;

    public NotificationsController(TarasolDbContext db, ICurrentUserService currentUser, IServerClock clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public sealed record NotificationDto(Guid Id, Guid? CorrespondenceId, string Category, string TitleAr, string MessageAr, string Severity, bool IsRead, DateTimeOffset CreatedAtUtc);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> List([FromQuery] bool unreadOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = _db.NotificationItems.AsNoTracking().Where(n => n.RecipientUserId == userId);
        if (unreadOnly)
        {
            q = q.Where(n => !n.IsRead);
        }

        var items = await q
            .OrderByDescending(n => n.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(n.Id, n.CorrespondenceId, n.Category, n.TitleAr, n.MessageAr, n.Severity, n.IsRead, new DateTimeOffset(n.CreatedAtUtc, TimeSpan.Zero)))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var notif = await _db.NotificationItems.FirstOrDefaultAsync(n => n.Id == id && n.RecipientUserId == userId, cancellationToken);
        if (notif is not null)
        {
            notif.MarkRead(_clock.UtcNow.UtcDateTime);
            await _db.SaveChangesAsync(cancellationToken);
        }
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var utcNow = _clock.UtcNow.UtcDateTime;
        await _db.NotificationItems
            .Where(n => n.RecipientUserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(
                s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAtUtc, utcNow),
                cancellationToken);
        return NoContent();
    }
}
