using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/attachments")]
[Authorize]
public sealed class AttachmentsController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IFileVaultService _vault;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;
    private readonly IHijriClockService _hijriClock;
    private readonly IForensicWatermarkService _forensicWatermark;
    private readonly IEffectivePermissionResolver _permissions;
    private readonly ICorrespondenceCustodyService _custody;

    public AttachmentsController(
        TarasolDbContext db,
        IFileVaultService vault,
        ICorrespondenceVisibilityFilter visibility,
        ICurrentUserService currentUser,
        IServerClock clock,
        IHijriClockService hijriClock,
        IForensicWatermarkService forensicWatermark,
        IEffectivePermissionResolver permissions,
        ICorrespondenceCustodyService custody)
    {
        _db = db;
        _vault = vault;
        _visibility = visibility;
        _currentUser = currentUser;
        _clock = clock;
        _hijriClock = hijriClock;
        _forensicWatermark = forensicWatermark;
        _permissions = permissions;
        _custody = custody;
    }

    public sealed record AttachmentUploadResponse(Guid Id, string OriginalFileName, string Sha256Hash, long SizeBytes);

    [HttpPost("correspondences/{correspondenceId:guid}")]
    [AuthorizePermission("Correspondence.Edit")]
    [RequestSizeLimit(28_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 28_000_000)]
    [ProducesResponseType(typeof(AttachmentUploadResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<AttachmentUploadResponse>> Upload(
        Guid correspondenceId,
        IFormFile? file,
        [FromQuery] AttachmentScanMode scanMode = AttachmentScanMode.DigitalUpload,
        [FromQuery] bool isPrimaryDocument = false,
        [FromQuery] int pageCount = 1,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            throw new DomainRuleException("BR-FILE-EMPTY", "الملف المرفق مطلوب ولا يمكن أن يكون فارغاً.");
        }

        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var corrEntity = await _db.Correspondences.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == correspondenceId, cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);
        if (corrEntity.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVE-IMMUTABLE", "لا يمكن إضافة مرفقات لمعاملة مؤرشفة أو مغلقة.");
        }
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corrEntity, _clock.UtcNow.UtcDateTime, cancellationToken);
        if (await _db.DigitalSignatures.AsNoTracking().AnyAsync(s => s.CorrespondenceId == correspondenceId && s.Status == DigitalSignatureStatus.Valid, cancellationToken))
        {
            throw new DomainRuleException("BR-SIGN-LOCK", "المعاملة معتمدة بتوقيع إلكتروني سارٍ؛ لإضافة مرفق جديد يلزم إبطال التوقيع لإعادة الإصدار أولاً.");
        }

        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var (activeYear, hijriNowStr, utcOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var parsedHijri = OfficialHijriDate.Parse(hijriNowStr);
        var attId = Guid.NewGuid();

        await using var stream = file.OpenReadStream();
        var stored = await _vault.SaveEncryptedAsync(
            stream, file.FileName, file.ContentType, activeYear, parsedHijri.Month, attId, cancellationToken);

        var attachment = new Attachment(
            attId,
            correspondenceId,
            file.FileName,
            stored.StoragePath,
            string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            Path.GetExtension(file.FileName),
            stored.FileSizeBytes,
            stored.Sha256Hash,
            stored.EncryptionKeyVersion,
            Math.Max(1, pageCount),
            scanMode,
            isPrimaryDocument,
            userId,
            utcOffset.UtcDateTime);

        _db.Attachments.Add(attachment);
        await _db.SaveChangesAsync(cancellationToken);

        return Created($"/api/attachments/{attachment.Id}/download",
            new AttachmentUploadResponse(attachment.Id, attachment.OriginalFileName, attachment.Sha256Hash, attachment.SizeBytes));
    }

    [HttpGet("{id:guid}/download")]
    [AuthorizePermission("Inbox.Read")]
    public async Task<IActionResult> Download(
        Guid id,
        [FromQuery] string? mode = null,
        CancellationToken cancellationToken = default)
    {
        var att = await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Attachment), id);

        if (!await _visibility.CanAccessCorrespondenceAsync(att.CorrespondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Attachment), id);
        }

        var actorId = _currentUser.UserId ?? Guid.Empty;
        var username = _currentUser.Username ?? "system";

        var requestedAction = string.IsNullOrWhiteSpace(mode)
            ? "DownloadStamped"
            : mode.Trim() switch
            {
                "ViewRendered" => "ViewRendered",
                "PrintStamped" => "PrintStamped",
                "ExportZip" => "ExportZip",
                "LetterAttach" => "LetterAttach",
                "DownloadStamped" => "DownloadStamped",
                _ => throw new DomainRuleException("BR-ATTACH-MODE", "وضع عرض المرفق غير صالح.")
            };

        if (requestedAction == "PrintStamped")
        {
            var canPrint = actorId != Guid.Empty && (
                await _permissions.HasPermissionAsync(actorId, "Correspondence.Export", cancellationToken)
                || await _permissions.HasPermissionAsync(actorId, "Reports.Export", cancellationToken));
            if (!canPrint)
            {
                throw new ForbiddenAccessException("BR-ATTACH-PRINT", "لا تملك صلاحية طباعة المرفقات من داخل العارض.");
            }
        }

        if (requestedAction == "ExportZip")
        {
            if (actorId == Guid.Empty || !await _permissions.HasPermissionAsync(actorId, "Archive.Export", cancellationToken))
            {
                throw new ForbiddenAccessException("BR-ARCHIVE-EXPORT", "لا تملك صلاحية تصدير حزم الأرشيف (Archive.Export).");
            }

            var folderIds = await _db.CorrespondenceArchiveRecords
                .AsNoTracking()
                .Where(r => r.CorrespondenceId == att.CorrespondenceId && r.ArchiveFolderId != null)
                .Select(r => r.ArchiveFolderId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);

            if (folderIds.Count > 0)
            {
                Guid? roleId = null;
                if (!string.IsNullOrWhiteSpace(_currentUser.RoleCode))
                {
                    roleId = await _db.RoleTemplates.AsNoTracking()
                        .Where(r => r.Code == _currentUser.RoleCode)
                        .Select(r => (Guid?)r.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                foreach (var fid in folderIds)
                {
                    var acls = await _db.FolderPermissions.AsNoTracking().Where(fp => fp.FolderId == fid).ToListAsync(cancellationToken);
                    if (acls.Count > 0 && !acls.Any(fp =>
                            ((fp.UserId.HasValue && fp.UserId.Value == actorId) ||
                             (roleId.HasValue && fp.RoleTemplateId.HasValue && fp.RoleTemplateId.Value == roleId.Value)) &&
                            fp.CanExport))
                    {
                        throw new ForbiddenAccessException("BR-FOLDER-EXPORT", "لا تملك صلاحية التصدير من المجلد الموضوعي المؤرشفة فيه هذه المعاملة.");
                    }
                }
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

        await using var decryptedStream = await _vault.OpenDecryptedStreamAsync(
            att.StoredRelativePath, att.Sha256Hash, att.Id, actorId, cancellationToken);
        using var ms = new MemoryStream();
        await decryptedStream.CopyToAsync(ms, cancellationToken);
        var originalBytes = ms.ToArray();

        var (_, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var traceEventCode = $"ACC-{utcNow:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
        var actionType = requestedAction;

        var stamped = await _forensicWatermark.StampAttachmentAsync(
            originalBytes,
            att.OriginalFileName,
            att.MimeType,
            att.Sha256Hash,
            traceEventCode,
            traceCode,
            fullNameAr,
            hijriNow,
            cancellationToken);

        var clientHostRaw = Request.Headers["X-Tarasol-Client-Host"].FirstOrDefault();
        var recordedHost = !string.IsNullOrWhiteSpace(clientHostRaw)
            ? $"client:{new string(clientHostRaw.Trim().Where(ch => !char.IsControl(ch)).Take(120).ToArray())}"
            : $"server:{Environment.MachineName}";
        if (recordedHost.Length > 150) recordedHost = recordedHost[..150];

        _db.AttachmentAccessLogs.Add(new AttachmentAccessLog(
            utcNow.UtcDateTime,
            actorId,
            username,
            traceCode,
            att.Id,
            att.CorrespondenceId,
            actionType,
            stamped.TraceEventCode,
            stamped.DeliveredSha256,
            stamped.OriginalSha256,
            recordedHost,
            _currentUser.IpAddress));
        if (requestedAction == "PrintStamped")
        {
            _db.DocumentPrintLogs.Add(new Tarasol.Domain.Entities.Reports.DocumentPrintLog(
                utcNow.UtcDateTime,
                actorId,
                username,
                "ATTACHMENT-PRINT",
                att.CorrespondenceId,
                PrintType.CoverSheet,
                "PRINT",
                $"REF:{traceCode} | TRACE:{stamped.TraceEventCode} | PRINT:{att.OriginalFileName}"[..Math.Min(300, $"REF:{traceCode} | TRACE:{stamped.TraceEventCode} | PRINT:{att.OriginalFileName}".Length)],
                stamped.DeliveredSha256[..Math.Min(64, stamped.DeliveredSha256.Length)],
                1,
                recordedHost));
        }

        await _db.SaveChangesAsync(cancellationToken);

        var downloadName = att.OriginalFileName;
        if (string.Equals(stamped.ContentType, "image/png", StringComparison.OrdinalIgnoreCase))
        {
            var ext = Path.GetExtension(downloadName);
            if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
            {
                downloadName = Path.ChangeExtension(downloadName, ".png");
            }
        }

        Response.Headers["X-Tarasol-Original-Sha256"] = stamped.OriginalSha256;
        Response.Headers["X-Tarasol-Delivered-Sha256"] = stamped.DeliveredSha256;
        Response.Headers["X-Tarasol-Trace-Event"] = stamped.TraceEventCode;
        Response.Headers["X-Tarasol-Forensic-Code"] = stamped.ForensicTraceCode;

        return File(stamped.Content, stamped.ContentType, downloadName);
    }

    [HttpDelete("{id:guid}")]
    [AuthorizePermission("Correspondence.Delete")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var att = await _db.Attachments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Attachment), id);

        if (!await _visibility.CanAccessCorrespondenceAsync(att.CorrespondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Attachment), id);
        }

        throw new DomainRuleException("BR-ATTACH-IMMUTABLE", "لا يمكن حذف المرفق بعد حفظه في النظام — المعاينة والحذف متاحان قبل الحفظ فقط.");
    }
}
