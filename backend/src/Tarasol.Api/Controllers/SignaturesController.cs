using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/signatures")]
[Authorize]
public sealed class SignaturesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ISignaturePkiService _pki;
    private readonly ICurrentUserService _currentUser;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly IEffectivePermissionResolver _permissions;
    private readonly IServerClock _clock;
    private readonly IForensicWatermarkService _forensicWatermark;
    private readonly IHijriClockService _hijriClock;

    public SignaturesController(
        TarasolDbContext db,
        ISignaturePkiService pki,
        ICurrentUserService currentUser,
        ICorrespondenceVisibilityFilter visibility,
        IEffectivePermissionResolver permissions,
        IServerClock clock,
        IForensicWatermarkService forensicWatermark,
        IHijriClockService hijriClock)
    {
        _db = db;
        _pki = pki;
        _currentUser = currentUser;
        _visibility = visibility;
        _permissions = permissions;
        _clock = clock;
        _forensicWatermark = forensicWatermark;
        _hijriClock = hijriClock;
    }

    public sealed record ChangeSigningPinRequest(string CurrentPin, string NewPin);
    public sealed record SignAttachmentRequest(string SigningPin, Guid? ActingForUserId = null, bool IncludeOfficialStamp = true);
    public sealed record ReissueRevokeRequest(string ReasonAr);

    [HttpGet("me")]
    [ProducesResponseType(typeof(MySignatureProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MySignatureProfileDto>> GetMySignatureProfile(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        return Ok(await _pki.GetMyProfileAsync(userId, cancellationToken));
    }

    [HttpPost("me/visual-signature")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> UploadMyVisualSignature(IFormFile file, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        if (file is null || file.Length == 0)
        {
            throw new DomainRuleException("BR-SIGN-IMG-EMPTY", "يرجى تحديد أو رسم صورة التوقيع.");
        }

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);
        await _pki.UploadMyVisualSignatureAsync(userId, ms.ToArray(), file.FileName, cancellationToken);
        return NoContent();
    }

    [HttpGet("me/visual-signature/image")]
    public async Task<IActionResult> GetMyVisualSignatureImage(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var bytes = await _pki.GetUserVisualSignaturePngAsync(userId, cancellationToken);
        if (bytes is null || bytes.Length == 0) return NotFound();
        return File(bytes, "image/png");
    }

    [HttpPost("me/change-pin")]
    public async Task<IActionResult> ChangeMySigningPin([FromBody] ChangeSigningPinRequest req, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        await _pki.ChangeMySigningPinAsync(userId, req.CurrentPin, req.NewPin, cancellationToken);
        return NoContent();
    }

    [HttpGet("stamps/{stampId:guid}/image")]
    public async Task<IActionResult> GetStampImage(Guid stampId, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var stamp = await _db.OfficialStamps.AsNoTracking()
            .Where(s => s.Id == stampId && s.IsActive)
            .Select(s => new { s.Id, s.DepartmentId })
            .FirstOrDefaultAsync(cancellationToken);
        if (stamp is null) return NotFound();

        var isItAdmin = _currentUser.IsAdminApp && string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);
        var hasSignPerm = await _permissions.HasPermissionAsync(userId, "Correspondence.Sign", cancellationToken);
        var sameDept = stamp.DepartmentId.HasValue && _currentUser.DepartmentId == stamp.DepartmentId;
        var assignedToMe = await _db.UserSignatureProfiles.AsNoTracking()
            .AnyAsync(p => p.UserId == userId && p.OfficialStampId == stampId, cancellationToken);

        if (!isItAdmin && !assignedToMe && !(hasSignPerm && (!stamp.DepartmentId.HasValue || sameDept)))
        {
            throw new ForbiddenAccessException("BR-STAMP-ACCESS", "لا تملك صلاحية الوصول إلى صورة هذا الختم الرسمي.");
        }

        var bytes = await _pki.GetOfficialStampPngAsync(stampId, cancellationToken);
        if (bytes is null || bytes.Length == 0) return NotFound();
        return File(bytes, "image/png");
    }

    [HttpPost("sign-letter")]
    [AuthorizePermission("Correspondence.Sign")]
    [ProducesResponseType(typeof(SignDocumentResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SignDocumentResponseDto>> SignLetter(
        [FromBody] SignLetterCommand req,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        return Ok(await _pki.SignLetterAsync(userId, req, cancellationToken));
    }

    [HttpPost("sign-attachment/{attachmentId:guid}")]
    [AuthorizePermission("Correspondence.Sign")]
    [ProducesResponseType(typeof(SignDocumentResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SignDocumentResponseDto>> SignAttachment(
        Guid attachmentId,
        [FromBody] SignAttachmentRequest req,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        return Ok(await _pki.SignExistingAttachmentAsync(userId, new SignAttachmentCommand(attachmentId, req.SigningPin, req.ActingForUserId, req.IncludeOfficialStamp), cancellationToken));
    }

    [HttpGet("correspondences/{correspondenceId:guid}")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(IReadOnlyList<DigitalSignatureItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DigitalSignatureItemDto>>> ListCorrespondenceSignatures(
        Guid correspondenceId,
        CancellationToken cancellationToken)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var items = await _db.DigitalSignatures
            .AsNoTracking()
            .Where(s => s.CorrespondenceId == correspondenceId)
            .OrderByDescending(s => s.SignedAtUtc)
            .Select(s => new DigitalSignatureItemDto(
                s.Id,
                s.CorrespondenceId,
                s.AttachmentId,
                s.SignerNameSnapshotAr,
                s.SignerTitleSnapshotAr,
                s.SigningAuthorityLevelSnapshot,
                s.CertificateSerialSnapshot,
                s.ActingForUserId,
                s.ActingForNameSnapshotAr,
                s.DocumentSha256,
                s.SignatureAlgorithm,
                new DateTimeOffset(s.SignedAtUtc, TimeSpan.Zero),
                s.SignedHijriDate,
                s.Status,
                s.RevokedAtUtc.HasValue ? new DateTimeOffset(s.RevokedAtUtc.Value, TimeSpan.Zero) : null,
                s.RevocationReasonAr))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpPost("correspondences/{correspondenceId:guid}/reissue-revoke")]
    [AuthorizePermission("Correspondence.Sign")]
    public async Task<IActionResult> ReissueRevoke(
        Guid correspondenceId,
        [FromBody] ReissueRevokeRequest req,
        CancellationToken cancellationToken)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        await _pki.RevokeCorrespondenceSignaturesForReissueAsync(userId, correspondenceId, req.ReasonAr, cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/download")]
    [AuthorizePermission("Inbox.Read")]
    public async Task<IActionResult> DownloadSignedPdf(
        Guid id,
        [FromQuery] string? mode = null,
        CancellationToken cancellationToken = default)
    {
        var sigMeta = await _db.DigitalSignatures
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new { s.Id, s.CorrespondenceId, s.SignerUserId, s.ActingForUserId, s.DocumentSha256 })
            .FirstOrDefaultAsync(cancellationToken);
        if (sigMeta is null) return NotFound();

        if (sigMeta.CorrespondenceId.HasValue)
        {
            if (!await _visibility.CanAccessCorrespondenceAsync(sigMeta.CorrespondenceId.Value, cancellationToken))
            {
                return NotFound();
            }
        }
        else
        {
            var userId = _currentUser.UserId ?? Guid.Empty;
            var isItAdmin = _currentUser.IsAdminApp && string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);
            if (!isItAdmin && sigMeta.SignerUserId != userId && sigMeta.ActingForUserId != userId)
            {
                return NotFound();
            }
        }

        var pdfBytes = await _pki.GetSignedDocumentPdfAsync(id, cancellationToken);
        if (pdfBytes is null || pdfBytes.Length == 0) return NotFound();

        if (string.IsNullOrWhiteSpace(mode))
        {
            return File(pdfBytes, "application/pdf", $"signed-{id:N}.pdf");
        }

        var action = mode.Trim() switch
        {
            "ViewRendered" => "ViewRendered",
            "PrintStamped" => "PrintStamped",
            _ => throw new DomainRuleException("BR-SIGN-MODE", "وضع عرض المستند الموقّع غير صالح.")
        };

        var actorId = _currentUser.UserId ?? Guid.Empty;
        var username = _currentUser.Username ?? "system";
        if (action == "PrintStamped")
        {
            var canPrint = actorId != Guid.Empty && (
                await _permissions.HasPermissionAsync(actorId, "Correspondence.Export", cancellationToken)
                || await _permissions.HasPermissionAsync(actorId, "Reports.Export", cancellationToken));
            if (!canPrint)
            {
                throw new ForbiddenAccessException("BR-SIGN-PRINT", "لا تملك صلاحية طباعة المستند الموقّع من داخل العارض.");
            }
        }

        var traceCode = _currentUser.ForensicTraceCode;
        string? fullNameAr = null;
        if (actorId != Guid.Empty)
        {
            var userMeta = await _db.Users.AsNoTracking()
                .Where(u => u.Id == actorId)
                .Select(u => new { u.ForensicTraceCode, FullName = u.Employee.FullNameAr })
                .FirstOrDefaultAsync(cancellationToken);
            if (userMeta is not null)
            {
                if (string.IsNullOrWhiteSpace(traceCode)) traceCode = userMeta.ForensicTraceCode;
                fullNameAr = userMeta.FullName;
            }
        }
        if (string.IsNullOrWhiteSpace(traceCode)) traceCode = "TR-SYS0-0";

        var (_, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var eventCode = $"SIG-{utcNow:yyyyMMdd}-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(3))}";
        var origSha = string.IsNullOrWhiteSpace(sigMeta.DocumentSha256)
            ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdfBytes))
            : sigMeta.DocumentSha256;

        var stamped = await _forensicWatermark.StampAttachmentAsync(
            pdfBytes,
            $"signed-{id:N}.pdf",
            "application/pdf",
            origSha,
            eventCode,
            traceCode,
            fullNameAr,
            hijriNow,
            cancellationToken);

        var host = Request.Headers["X-Tarasol-Client-Host"].FirstOrDefault();
        var recordedHost = !string.IsNullOrWhiteSpace(host)
            ? $"client:{new string(host.Trim().Where(ch => !char.IsControl(ch)).Take(120).ToArray())}"
            : $"server:{Environment.MachineName}";

        if (action == "PrintStamped")
        {
            _db.DocumentPrintLogs.Add(new Tarasol.Domain.Entities.Reports.DocumentPrintLog(
                utcNow.UtcDateTime,
                actorId,
                username,
                "SIGNED-PDF-PRINT",
                sigMeta.CorrespondenceId,
                Tarasol.Domain.Enums.PrintType.OfficialLetter,
                "PRINT",
                $"REF:{traceCode} | TRACE:{stamped.TraceEventCode} | SIG:{id:N}"[..Math.Min(300, $"REF:{traceCode} | TRACE:{stamped.TraceEventCode} | SIG:{id:N}".Length)],
                stamped.DeliveredSha256[..Math.Min(64, stamped.DeliveredSha256.Length)],
                1,
                recordedHost));
        }

        _db.AuditLogs.Add(new AuditLog(
            utcNow.UtcDateTime,
            actorId == Guid.Empty ? null : actorId,
            username,
            _currentUser.SessionId,
            _currentUser.IpAddress,
            action == "PrintStamped" ? "SignedDocument.Printed" : "SignedDocument.Viewed",
            "DigitalSignature",
            id.ToString(),
            null,
            null,
            null,
            $"{(action == "PrintStamped" ? "طباعة" : "عرض")} المستند الموقّع رقمياً ({stamped.TraceEventCode})"));
        await _db.SaveChangesAsync(cancellationToken);

        Response.Headers["X-Tarasol-Original-Sha256"] = stamped.OriginalSha256;
        Response.Headers["X-Tarasol-Delivered-Sha256"] = stamped.DeliveredSha256;
        Response.Headers["X-Tarasol-Trace-Event"] = stamped.TraceEventCode;
        Response.Headers["X-Tarasol-Forensic-Code"] = stamped.ForensicTraceCode;
        return File(stamped.Content, stamped.ContentType, $"signed-{id:N}.pdf");
    }

    [HttpPost("verify-document")]
    [AuthorizePermission("Inbox.Read")]
    [EnableRateLimiting("sig-verify")]
    [RequestSizeLimit(26_214_400)]
    [ProducesResponseType(typeof(VerifySignatureResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<VerifySignatureResponseDto>> VerifyDocument(
        IFormFile? file = null,
        [FromForm] string? qrPayload = null,
        CancellationToken cancellationToken = default)
    {
        byte[]? pdfBytes = null;
        if (file is { Length: > 0 })
        {
            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, cancellationToken);
            pdfBytes = ms.ToArray();
        }

        var result = await _pki.VerifyDocumentOrQrAsync(pdfBytes, qrPayload, cancellationToken);

        // Enforce RLS metadata privacy when caller cannot view the backing correspondence
        if (result.CertificateSerial is not null)
        {
            var sigMeta = await _db.DigitalSignatures.AsNoTracking()
                .Where(s => s.CertificateSerialSnapshot == result.CertificateSerial && s.DocumentSha256 == result.DocumentSha256)
                .Select(s => new { s.CorrespondenceId, s.SignerUserId, s.ActingForUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (sigMeta is not null)
            {
                var userId = _currentUser.UserId ?? Guid.Empty;
                var isItAdmin = _currentUser.IsAdminApp && string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);
                var allowed = isItAdmin || (sigMeta.CorrespondenceId.HasValue
                    ? await _visibility.CanAccessCorrespondenceAsync(sigMeta.CorrespondenceId.Value, cancellationToken)
                    : sigMeta.SignerUserId == userId || sigMeta.ActingForUserId == userId);

                if (!allowed)
                {
                    result = new VerifySignatureResponseDto(
                        result.IsValid, result.Tampered, "SIGNATURE_ACCESS_RESTRICTED",
                        "التوقيع مسجل في النظام، لكن تفاصيل الوثيقة خارج نطاق صلاحية الاطلاع الخاصة بك.",
                        null, null, result.WasCertificateValidAtSigning,
                        null, null, null, null, null, null, null);
                }
            }
        }

        _db.AuditLogs.Add(new AuditLog(
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId,
            _currentUser.Username ?? "system",
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "SignatureVerify",
            "DigitalSignature",
            result.StatusCode,
            null,
            null,
            null,
            $"التحقق من توقيع إلكتروني — النتيجة: {result.StatusCode}"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(result);
    }
}
