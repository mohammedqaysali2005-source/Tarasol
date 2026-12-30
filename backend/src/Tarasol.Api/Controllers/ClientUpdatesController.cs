using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/client")]
public sealed class ClientUpdatesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;

    public ClientUpdatesController(TarasolDbContext db, IServerClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public sealed record ClientUpdatePolicyDto(
        string LatestVersion,
        string MinSupportedVersion,
        string ReleaseNotesAr,
        string UpdatesPath,
        int UpdateCheckIntervalMinutes,
        bool AllowDowngrade,
        DateTimeOffset ServerUtcNow);

    [HttpGet("update-policy")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ClientUpdatePolicyDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ClientUpdatePolicyDto>> GetUpdatePolicy(CancellationToken cancellationToken)
    {
        var keys = new[]
        {
            "Client.LatestVersion",
            "Client.MinSupportedVersion",
            "Client.ReleaseNotesAr",
            "Client.UpdatesPath",
            "Client.UpdateCheckIntervalMinutes",
            "Client.AllowDowngrade"
        };

        var values = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var latest = values.TryGetValue("Client.LatestVersion", out var lv) && !string.IsNullOrWhiteSpace(lv) ? lv.Trim() : "2.2.0";
        var minSupported = values.TryGetValue("Client.MinSupportedVersion", out var mv) && !string.IsNullOrWhiteSpace(mv) ? mv.Trim() : "2.0.0";
        var notes = values.TryGetValue("Client.ReleaseNotesAr", out var rn) ? rn : string.Empty;
        var updatesPath = values.TryGetValue("Client.UpdatesPath", out var up) && !string.IsNullOrWhiteSpace(up) ? up.Trim().TrimEnd('/') : "/updates";
        var interval = values.TryGetValue("Client.UpdateCheckIntervalMinutes", out var iv) && int.TryParse(iv, out var parsedIv)
            ? Math.Clamp(parsedIv, 5, 1440)
            : 60;
        var allowDowngrade = values.TryGetValue("Client.AllowDowngrade", out var ad) && bool.TryParse(ad, out var parsedAd) && parsedAd;

        return Ok(new ClientUpdatePolicyDto(
            latest,
            minSupported,
            notes,
            updatesPath,
            interval,
            allowDowngrade,
            _clock.UtcNow));
    }
}
