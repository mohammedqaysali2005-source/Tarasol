using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/signatures")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminSignaturesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ISignaturePkiService _pki;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminSignaturesController(
        TarasolDbContext db,
        ISignaturePkiService pki,
        IServerClock clock,
        ICurrentUserService currentUser)
    {
        _db = db;
        _pki = pki;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record UpdateOfficialStampRequest(string NameAr, Guid? DepartmentId, bool IsActive);
    public sealed record ResetSigningPinRequest(string TemporaryPin);
    public sealed record RevokeCertificateRequest(string ReasonAr);
    public sealed record RenewCertificateRequest(string? TemporaryPin = null);

    [HttpGet("stamps")]
    [ProducesResponseType(typeof(IReadOnlyList<OfficialStampDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<OfficialStampDto>>> ListStamps(CancellationToken cancellationToken)
    {
        var deptNames = await _db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.NameAr, cancellationToken);
        var stamps = await _db.OfficialStamps.AsNoTracking().OrderBy(s => s.Code).ToListAsync(cancellationToken);

        return Ok(stamps.Select(s => new OfficialStampDto(
            s.Id,
            s.Code,
            s.NameAr,
            s.DepartmentId,
            s.DepartmentId.HasValue ? deptNames.GetValueOrDefault(s.DepartmentId.Value) : null,
            s.IsActive,
            $"/api/signatures/stamps/{s.Id}/image")).ToList());
    }

    [HttpPost("stamps")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    [ProducesResponseType(typeof(OfficialStampDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<OfficialStampDto>> CreateStamp(
        [FromForm] string code,
        [FromForm] string nameAr,
        [FromForm] Guid? departmentId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new DomainRuleException("BR-STAMP-FILE", "يرجى إرفاق صورة الختم الرسمي.");
        }

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);
        var created = await _pki.CreateOfficialStampAsync(code, nameAr, departmentId, ms.ToArray(), cancellationToken);
        return Created($"/api/signatures/stamps/{created.Id}/image", created);
    }

    [HttpPut("stamps/{id:guid}")]
    public async Task<IActionResult> UpdateStamp(Guid id, [FromBody] UpdateOfficialStampRequest req, CancellationToken cancellationToken)
    {
        var stamp = await _db.OfficialStamps.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(OfficialStamp), id);
        stamp.UpdateDetails(req.NameAr, req.DepartmentId, req.IsActive, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("stamps/{id:guid}")]
    public async Task<IActionResult> DeleteStamp(Guid id, CancellationToken cancellationToken)
    {
        var stamp = await _db.OfficialStamps.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(OfficialStamp), id);
        stamp.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("profiles")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminSignatureProfileSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminSignatureProfileSummaryDto>>> ListProfiles(CancellationToken cancellationToken)
    {
        var list = await _db.UserSignatureProfiles
            .AsNoTracking()
            .Include(p => p.User).ThenInclude(u => u.Employee).ThenInclude(e => e.Department)
            .Include(p => p.OfficialStamp)
            .OrderBy(p => p.User.Username)
            .Select(p => new AdminSignatureProfileSummaryDto(
                p.UserId,
                p.User.Username,
                p.User.Employee.FullNameAr,
                p.User.Employee.Department.NameAr,
                p.IsSigningEnabled,
                p.SigningAuthorityLevel,
                p.PrintedTitleAr,
                p.OfficialStampId,
                p.OfficialStamp != null ? p.OfficialStamp.NameAr : null,
                !string.IsNullOrWhiteSpace(p.VisualSignaturePath),
                p.CertificateSerial,
                p.CertificateStatus,
                p.MustChangeSigningPin,
                p.IssuedAtUtc.HasValue ? new DateTimeOffset(p.IssuedAtUtc.Value, TimeSpan.Zero) : null,
                p.ExpiresAtUtc.HasValue ? new DateTimeOffset(p.ExpiresAtUtc.Value, TimeSpan.Zero) : null,
                p.RevokedAtUtc.HasValue ? new DateTimeOffset(p.RevokedAtUtc.Value, TimeSpan.Zero) : null,
                p.RevocationReasonAr,
                p.FailedPinAttempts,
                p.PinLockoutEndUtc.HasValue ? new DateTimeOffset(p.PinLockoutEndUtc.Value, TimeSpan.Zero) : null))
            .ToListAsync(cancellationToken);

        return Ok(list);
    }

    [HttpPost("users/{userId:guid}/configure")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> ConfigureUserSignature(
        Guid userId,
        [FromForm] bool isSigningEnabled,
        [FromForm] byte signingAuthorityLevel,
        [FromForm] string? printedTitleAr,
        [FromForm] Guid? officialStampId,
        [FromForm] string? temporarySigningPin,
        [FromForm] bool mustChangeSigningPin = true,
        IFormFile? visualSignatureFile = null,
        CancellationToken cancellationToken = default)
    {
        byte[]? sigBytes = null;
        if (visualSignatureFile is { Length: > 0 })
        {
            await using var ms = new MemoryStream();
            await visualSignatureFile.CopyToAsync(ms, cancellationToken);
            sigBytes = ms.ToArray();
        }

        await _pki.ProvisionOrUpdateUserProfileAsync(new ProvisionSignatureProfileCommand(
            userId,
            isSigningEnabled,
            signingAuthorityLevel,
            printedTitleAr ?? string.Empty,
            officialStampId,
            temporarySigningPin,
            mustChangeSigningPin,
            sigBytes), cancellationToken);

        return NoContent();
    }

    [HttpPost("users/{userId:guid}/reset-pin")]
    public async Task<IActionResult> ResetPin(Guid userId, [FromBody] ResetSigningPinRequest req, CancellationToken cancellationToken)
    {
        await _pki.AdminResetSigningPinAsync(userId, req.TemporaryPin, cancellationToken);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/revoke")]
    public async Task<IActionResult> Revoke(Guid userId, [FromBody] RevokeCertificateRequest req, CancellationToken cancellationToken)
    {
        await _pki.RevokeUserCertificateAsync(userId, req.ReasonAr, cancellationToken);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/renew")]
    public async Task<IActionResult> Renew(Guid userId, [FromBody] RenewCertificateRequest? req, CancellationToken cancellationToken)
    {
        await _pki.RenewUserCertificateAsync(userId, req?.TemporaryPin, cancellationToken);
        return NoContent();
    }
}
