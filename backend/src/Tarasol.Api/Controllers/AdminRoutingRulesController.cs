using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/routing-rules")]
[Authorize(Roles = RoleCodes.ItSystemAdmin)]
public sealed class AdminRoutingRulesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminRoutingRulesController(TarasolDbContext db, IServerClock clock, ICurrentUserService currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record RoutingRuleDto(
        Guid Id,
        Guid? FromDepartmentId,
        string? FromRoleCode,
        Guid? ToDepartmentId,
        string? ToRoleCode,
        bool AllowExclusive,
        bool AllowSharedNeedsReply,
        bool AllowSharedForInfo,
        bool AllowInternalAssignment,
        bool IsAllowed,
        bool IsActive,
        string? NotesAr);

    public sealed record TrackingRuleDto(
        Guid Id,
        Guid? DepartmentId,
        string? RoleCode,
        Guid? UserId,
        bool CanViewAllTimelines,
        bool CanAssignInternally,
        bool IsActive,
        string? NotesAr);

    public sealed record DepartmentManagerStatusDto(
        Guid DepartmentId,
        string Code,
        string NameAr,
        Guid? ManagerEmployeeId,
        string? ManagerNameAr,
        bool HasActiveManager);

    public sealed record RoutingRulesOverviewDto(
        IReadOnlyList<RoutingRuleDto> RoutingRules,
        IReadOnlyList<TrackingRuleDto> TrackingRules,
        IReadOnlyList<DepartmentManagerStatusDto> Departments);

    public sealed record UpsertRoutingRuleRequest(
        Guid? FromDepartmentId,
        string? FromRoleCode,
        Guid? ToDepartmentId,
        string? ToRoleCode,
        bool AllowExclusive = true,
        bool AllowSharedNeedsReply = true,
        bool AllowSharedForInfo = true,
        bool AllowInternalAssignment = true,
        bool IsAllowed = true,
        bool IsActive = true,
        string? NotesAr = null);

    public sealed record UpsertTrackingRuleRequest(
        Guid? DepartmentId,
        string? RoleCode,
        Guid? UserId,
        bool CanViewAllTimelines = true,
        bool CanAssignInternally = true,
        bool IsActive = true,
        string? NotesAr = null);

    [HttpGet("overview")]
    public async Task<ActionResult<RoutingRulesOverviewDto>> GetOverview(CancellationToken ct)
    {
        var rules = await _db.RoutingRules.AsNoTracking()
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new RoutingRuleDto(
                r.Id, r.FromDepartmentId, r.FromRoleCode, r.ToDepartmentId, r.ToRoleCode,
                r.AllowExclusive, r.AllowSharedNeedsReply, r.AllowSharedForInfo, r.AllowInternalAssignment,
                r.IsAllowed, r.IsActive, r.NotesAr))
            .ToListAsync(ct);

        var trackRules = await _db.TrackingRules.AsNoTracking()
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new TrackingRuleDto(
                r.Id, r.DepartmentId, r.RoleCode, r.UserId, r.CanViewAllTimelines, r.CanAssignInternally, r.IsActive, r.NotesAr))
            .ToListAsync(ct);

        var depts = await _db.Departments.AsNoTracking()
            .Where(d => d.IsActive)
            .OrderBy(d => d.DisplayOrder).ThenBy(d => d.NameAr)
            .Select(d => new { d.Id, d.Code, d.NameAr, d.ManagerEmployeeId })
            .ToListAsync(ct);

        var mgrEmpIds = depts.Where(d => d.ManagerEmployeeId.HasValue).Select(d => d.ManagerEmployeeId!.Value).Distinct().ToList();
        var activeMgrMap = mgrEmpIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _db.Users.AsNoTracking()
                .Where(u => mgrEmpIds.Contains(u.EmployeeId) && u.IsActive && !u.IsDeleted && !u.ExcludeFromInboxes && u.Employee.IsActive)
                .Select(u => new { u.EmployeeId, u.Employee.FullNameAr })
                .ToListAsync(ct))
              .GroupBy(x => x.EmployeeId)
              .ToDictionary(g => g.Key, g => g.First().FullNameAr);

        var deptStatuses = depts.Select(d => new DepartmentManagerStatusDto(
            d.Id, d.Code, d.NameAr, d.ManagerEmployeeId,
            d.ManagerEmployeeId.HasValue ? activeMgrMap.GetValueOrDefault(d.ManagerEmployeeId.Value) : null,
            d.ManagerEmployeeId.HasValue && activeMgrMap.ContainsKey(d.ManagerEmployeeId.Value))).ToList();

        return Ok(new RoutingRulesOverviewDto(rules, trackRules, deptStatuses));
    }

    [HttpPost("rules")]
    public async Task<ActionResult<RoutingRuleDto>> CreateRule([FromBody] UpsertRoutingRuleRequest req, CancellationToken ct)
    {
        var rule = new RoutingRule(
            req.FromDepartmentId, req.FromRoleCode, req.ToDepartmentId, req.ToRoleCode,
            req.AllowExclusive, req.AllowSharedNeedsReply, req.AllowSharedForInfo, req.AllowInternalAssignment,
            req.IsAllowed, req.NotesAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.RoutingRules.Add(rule);
        await _db.SaveChangesAsync(ct);
        return Ok(new RoutingRuleDto(rule.Id, rule.FromDepartmentId, rule.FromRoleCode, rule.ToDepartmentId, rule.ToRoleCode,
            rule.AllowExclusive, rule.AllowSharedNeedsReply, rule.AllowSharedForInfo, rule.AllowInternalAssignment,
            rule.IsAllowed, rule.IsActive, rule.NotesAr));
    }

    [HttpPut("rules/{id:guid}")]
    public async Task<IActionResult> UpdateRule(Guid id, [FromBody] UpsertRoutingRuleRequest req, CancellationToken ct)
    {
        var rule = await _db.RoutingRules.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(RoutingRule), id);
        rule.Update(req.FromDepartmentId, req.FromRoleCode, req.ToDepartmentId, req.ToRoleCode,
            req.AllowExclusive, req.AllowSharedNeedsReply, req.AllowSharedForInfo, req.AllowInternalAssignment,
            req.IsAllowed, req.IsActive, req.NotesAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("rules/{id:guid}")]
    public async Task<IActionResult> DeleteRule(Guid id, CancellationToken ct)
    {
        var rule = await _db.RoutingRules.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(RoutingRule), id);
        rule.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("tracking")]
    public async Task<ActionResult<TrackingRuleDto>> CreateTrackingRule([FromBody] UpsertTrackingRuleRequest req, CancellationToken ct)
    {
        var rule = new TrackingRule(
            req.DepartmentId, req.RoleCode, req.UserId, req.CanViewAllTimelines, req.CanAssignInternally,
            req.NotesAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.TrackingRules.Add(rule);
        await _db.SaveChangesAsync(ct);
        return Ok(new TrackingRuleDto(rule.Id, rule.DepartmentId, rule.RoleCode, rule.UserId,
            rule.CanViewAllTimelines, rule.CanAssignInternally, rule.IsActive, rule.NotesAr));
    }

    [HttpPut("tracking/{id:guid}")]
    public async Task<IActionResult> UpdateTrackingRule(Guid id, [FromBody] UpsertTrackingRuleRequest req, CancellationToken ct)
    {
        var rule = await _db.TrackingRules.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(TrackingRule), id);
        rule.Update(req.DepartmentId, req.RoleCode, req.UserId, req.CanViewAllTimelines, req.CanAssignInternally,
            req.IsActive, req.NotesAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("tracking/{id:guid}")]
    public async Task<IActionResult> DeleteTrackingRule(Guid id, CancellationToken ct)
    {
        var rule = await _db.TrackingRules.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(TrackingRule), id);
        rule.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
