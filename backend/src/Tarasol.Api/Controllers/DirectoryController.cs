using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Core;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/directory")]
[Authorize]
public sealed class DirectoryController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuthorityBrandingService _branding;
    private readonly IForensicWatermarkService _forensicWatermark;

    public DirectoryController(
        TarasolDbContext db,
        IServerClock clock,
        ICurrentUserService currentUser,
        IAuthorityBrandingService branding,
        IForensicWatermarkService forensicWatermark)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _branding = branding;
        _forensicWatermark = forensicWatermark;
    }

    public sealed record SectionDto(Guid Id, string Code, string NameAr, Guid DepartmentId);
    public sealed record DepartmentDto(Guid Id, string Code, string NameAr, Guid? ParentDepartmentId, IReadOnlyList<SectionDto> Sections);
    public sealed record EmployeeDto(Guid Id, string EmployeeNumber, string FullNameAr, string JobTitleAr, Guid DepartmentId, string DepartmentNameAr, Guid? SectionId, string? SectionNameAr);
    public sealed record ExternalEntityDto(Guid Id, string Code, string NameAr, string EntityTypeAr, string? GovernorateAr, string? Phone, string? Email, string? AddressAr, bool IsActive);
    public sealed record LetterTemplateDetailDto(
        Guid Id,
        string Code,
        string NameAr,
        string CategoryAr,
        string BodyTemplate,
        string? FooterText,
        string? DefaultHeaderLinesJson,
        string? DefaultFooterText,
        bool ShowBarcodeByDefault,
        bool RequiresOfficialSeal,
        bool IsActive);
    public sealed record LabelTemplateDetailDto(
        Guid Id,
        string Code,
        string NameAr,
        int WidthMm,
        int HeightMm,
        int Dpi,
        string ZplTemplate,
        bool IsDefault,
        bool IsActive);
    public sealed record CreateExternalEntityRequest(string Code, string NameAr, string EntityTypeAr, string? GovernorateAr = null, string? Phone = null, string? Email = null, string? AddressAr = null);
    public sealed record UpdateExternalEntityRequest(string NameAr, string EntityTypeAr, string? GovernorateAr = null, string? Phone = null, string? Email = null, string? AddressAr = null, bool IsActive = true);
    public sealed record LookupItemDto(Guid Id, string Category, string Code, string NameAr, int DisplayOrder);

    [HttpGet("departments")]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> GetDepartments(CancellationToken cancellationToken)
    {
        var depts = await _db.Departments
            .AsNoTracking()
            .Where(d => d.IsActive)
            .OrderBy(d => d.DisplayOrder)
            .Select(d => new DepartmentDto(
                d.Id, d.Code, d.NameAr, d.ParentDepartmentId,
                d.Sections.Where(s => s.IsActive).OrderBy(s => s.DisplayOrder).Select(s => new SectionDto(s.Id, s.Code, s.NameAr, s.DepartmentId)).ToList()))
            .ToListAsync(cancellationToken);
        return Ok(depts);
    }

    [HttpGet("employees")]
    public async Task<ActionResult<IReadOnlyList<EmployeeDto>>> GetEmployees([FromQuery] Guid? departmentId, [FromQuery] bool inboxEligibleOnly = true, CancellationToken cancellationToken = default)
    {
        var query = _db.Employees
            .AsNoTracking()
            .Where(e => e.IsActive);

        if (departmentId.HasValue)
        {
            query = query.Where(e => e.DepartmentId == departmentId.Value);
        }

        if (inboxEligibleOnly)
        {
            query = query.Where(e => e.User != null && e.User.IsActive && !e.User.ExcludeFromInboxes);
        }

        var items = await query
            .OrderBy(e => e.FullNameAr)
            .Select(e => new EmployeeDto(
                e.Id, e.EmployeeNumber, e.FullNameAr, e.JobTitleAr,
                e.DepartmentId, e.Department.NameAr,
                e.SectionId, e.Section != null ? e.Section.NameAr : null))
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpGet("external-entities")]
    [AuthorizePermission("Directory.Read")]
    public async Task<ActionResult<IReadOnlyList<ExternalEntityDto>>> GetExternalEntities([FromQuery] string? search, CancellationToken cancellationToken = default)
    {
        var query = _db.ExternalEntities.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var norm = ArabicTextNormalizer.Normalize(search);
            query = query.Where(e => e.NameNormalized.Contains(norm) || e.Code.Contains(search));
        }

        var items = await query
            .OrderBy(e => e.NameAr)
            .Select(e => new ExternalEntityDto(e.Id, e.Code, e.NameAr, e.EntityTypeAr, e.GovernorateAr, e.Phone, e.Email, e.AddressAr, e.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpPost("external-entities")]
    [AuthorizePermission("Directory.Create")]
    public async Task<ActionResult<ExternalEntityDto>> CreateExternalEntity([FromBody] CreateExternalEntityRequest req, CancellationToken cancellationToken)
    {
        var entity = new ExternalEntity(req.Code, req.NameAr, req.EntityTypeAr, req.GovernorateAr, req.Phone, req.Email, req.AddressAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.ExternalEntities.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new ExternalEntityDto(entity.Id, entity.Code, entity.NameAr, entity.EntityTypeAr, entity.GovernorateAr, entity.Phone, entity.Email, entity.AddressAr, entity.IsActive));
    }

    [HttpPut("external-entities/{id:guid}")]
    [AuthorizePermission("Directory.Edit")]
    public async Task<IActionResult> UpdateExternalEntity(Guid id, [FromBody] UpdateExternalEntityRequest req, CancellationToken cancellationToken)
    {
        var entity = await _db.ExternalEntities.FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ExternalEntity), id);

        entity.Update(req.NameAr, req.EntityTypeAr, req.GovernorateAr, req.Phone, req.Email, req.AddressAr, req.IsActive, _clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("lookups")]
    public async Task<ActionResult<IReadOnlyList<LookupItemDto>>> GetLookups([FromQuery] string? category, CancellationToken cancellationToken = default)
    {
        var query = _db.ReferenceLookupItems.AsNoTracking().Where(l => l.IsActive);
        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(l => l.Category == category);
        }

        var items = await query
            .OrderBy(l => l.Category).ThenBy(l => l.DisplayOrder)
            .Select(l => new LookupItemDto(l.Id, l.Category, l.Code, l.NameAr, l.DisplayOrder))
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [AllowAnonymous]
    [HttpGet("branding")]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> GetBranding(CancellationToken cancellationToken)
        => Ok(await _branding.GetBrandingAsync(cancellationToken));

    [AllowAnonymous]
    [HttpGet("branding/logo")]
    public async Task<IActionResult> GetBrandingLogo(CancellationToken cancellationToken)
    {
        var logo = await _branding.GetLogoAsync(cancellationToken);
        var quotedEtag = $"\"{logo.ETag}\"";
        Response.Headers.ETag = quotedEtag;
        Response.Headers.CacheControl = "public, max-age=300";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (logo.ContentType.Contains("svg", StringComparison.OrdinalIgnoreCase))
        {
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        }

        if (Request.Headers.IfNoneMatch.ToString().Contains(logo.ETag, StringComparison.Ordinal))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return File(logo.Content, logo.ContentType);
    }

    [HttpGet("letter-templates")]
    [ProducesResponseType(typeof(IReadOnlyList<LetterTemplateDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LetterTemplateDetailDto>>> GetLetterTemplates(CancellationToken cancellationToken)
        => Ok(await _db.LetterTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Code)
            .Select(t => new LetterTemplateDetailDto(
                t.Id, t.Code, t.NameAr, t.CategoryAr, t.BodyTemplate, t.FooterText,
                t.DefaultHeaderLinesJson, t.DefaultFooterText, t.ShowBarcodeByDefault, t.RequiresOfficialSeal, t.IsActive))
            .ToListAsync(cancellationToken));

    [HttpGet("label-templates")]
    [ProducesResponseType(typeof(IReadOnlyList<LabelTemplateDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LabelTemplateDetailDto>>> GetLabelTemplates(CancellationToken cancellationToken)
        => Ok(await _db.BarcodeLabelTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Code)
            .Select(t => new LabelTemplateDetailDto(
                t.Id, t.Code, t.NameAr, t.WidthMm, t.HeightMm, t.Dpi, t.ZplTemplate, t.IsDefault, t.IsActive))
            .ToListAsync(cancellationToken));

    [HttpGet("dlp-policy")]
    [ProducesResponseType(typeof(DlpWatermarkPolicyDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DlpWatermarkPolicyDto>> GetDlpPolicy(CancellationToken cancellationToken)
        => Ok(await _forensicWatermark.GetPolicyAsync(cancellationToken));
}
