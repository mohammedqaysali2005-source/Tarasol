using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/archive")]
[Authorize]
public sealed class ArchiveController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly IHijriClockService _hijriClock;
    private readonly ICurrentUserService _currentUser;

    public ArchiveController(
        TarasolDbContext db,
        ICorrespondenceVisibilityFilter visibility,
        IHijriClockService hijriClock,
        ICurrentUserService currentUser)
    {
        _db = db;
        _visibility = visibility;
        _hijriClock = hijriClock;
        _currentUser = currentUser;
    }

    public sealed record ArchiveBoxDto(Guid Id, string BoxNumber, string TitleAr, short HijriYear, string ShelfLocation, int Capacity, int StoredCount, short DisposalScheduledYearHijri, string StatusAr);
    public sealed record BoxCorrespondenceDto(Guid CorrespondenceId, string RegistryNumber, string Subject, short HijriYear, string FileCode, DateTimeOffset ArchivedAtUtc, int AttachmentCount, short RetentionExpiryHijriYear, string? ArchiveFolderNameAr = null);
    public sealed record CreateBoxRequest(string BoxNumber, string TitleAr, short HijriYear, Guid? DepartmentId, string ShelfLocation, string? AisleCode, string? RackCode, int Capacity, int RetentionYears);
    public sealed record AssignArchiveRequest(Guid CorrespondenceId, Guid ArchiveBoxId, string FileCode, string? Notes, Guid? ArchiveFolderId = null);
    public sealed record ArchiveFolderDto(Guid Id, Guid? ParentFolderId, string Code, string NameAr, Guid? DepartmentId, string? DepartmentNameAr, int DefaultRetentionYears, int RecordCount);
    public sealed record CreateArchiveFolderRequest(Guid? ParentFolderId, string Code, string NameAr, Guid? DepartmentId, int DefaultRetentionYears = 10);
    public sealed record FolderPermissionRequest(Guid? UserId, Guid? RoleTemplateId, bool CanRead, bool CanDeposit, bool CanExport);

    [HttpGet("boxes")]
    [AuthorizePermission("Archive.Read")]
    public async Task<ActionResult<IReadOnlyList<ArchiveBoxDto>>> GetBoxes([FromQuery] short? hijriYear = null, CancellationToken cancellationToken = default)
    {
        var visibleDepts = await GetVisibleDepartmentIdsAsync(cancellationToken);
        var query = _db.ArchiveBoxes.AsNoTracking();
        if (hijriYear.HasValue)
        {
            query = query.Where(b => b.HijriYear == hijriYear.Value);
        }
        if (visibleDepts is not null)
        {
            query = query.Where(b => b.DepartmentId == null || visibleDepts.Contains(b.DepartmentId.Value));
        }

        var boxes = await query
            .OrderByDescending(b => b.HijriYear).ThenBy(b => b.BoxNumber)
            .Select(b => new ArchiveBoxDto(
                b.Id, b.BoxNumber, b.TitleAr, b.HijriYear, b.ShelfLocation, b.Capacity,
                b.Records.Count(r => !r.IsDeleted), b.DisposalScheduledYearHijri, b.StatusAr))
            .ToListAsync(cancellationToken);
        return Ok(boxes);
    }

    [HttpPost("boxes")]
    [AuthorizePermission("Archive.Create")]
    public async Task<ActionResult<ArchiveBoxDto>> CreateBox([FromBody] CreateBoxRequest req, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(req.BoxNumber) || string.IsNullOrWhiteSpace(req.TitleAr))
        {
            throw new DomainRuleException("BR-ARCHIVE-BOX", "رقم الصندوق وعنوانه مطلوبان.");
        }
        if (req.Capacity <= 0 || req.RetentionYears < 0)
        {
            throw new DomainRuleException("BR-ARCHIVE-BOX", "سعة الصندوق يجب أن تكون أكبر من صفر ومدة الحفظ صفر أو أكثر.");
        }
        var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var box = new ArchiveBox(req.BoxNumber.Trim(), req.TitleAr.Trim(), req.HijriYear, req.DepartmentId, req.ShelfLocation?.Trim() ?? string.Empty, req.AisleCode, req.RackCode, req.Capacity, req.RetentionYears, nowOffset.UtcDateTime, _currentUser.UserId);
        _db.ArchiveBoxes.Add(box);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new ArchiveBoxDto(box.Id, box.BoxNumber, box.TitleAr, box.HijriYear, box.ShelfLocation, box.Capacity, 0, box.DisposalScheduledYearHijri, box.StatusAr));
    }

    [HttpPost("assign")]
    [AuthorizePermission("Archive.Edit")]
    public async Task<IActionResult> AssignToArchive([FromBody] AssignArchiveRequest req, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(req.FileCode))
        {
            throw new DomainRuleException("BR-ARCHIVE-FILECODE", "رمز الملف الأرشيفي مطلوب.");
        }
        if (!await _visibility.CanAccessCorrespondenceAsync(req.CorrespondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), req.CorrespondenceId);
        }

        var corr = await _db.Correspondences.FirstOrDefaultAsync(c => c.Id == req.CorrespondenceId, cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), req.CorrespondenceId);
        var box = await _db.ArchiveBoxes.FirstOrDefaultAsync(b => b.Id == req.ArchiveBoxId, cancellationToken)
            ?? throw new NotFoundException(nameof(ArchiveBox), req.ArchiveBoxId);

        if (box.StatusAr != "نشط")
        {
            throw new DomainRuleException("BR-ARCHIVE-BOX-CLOSED", "الصندوق الأرشيفي غير نشط ولا يقبل إيداعات جديدة.");
        }

        if (await _db.CorrespondenceArchiveRecords.AsNoTracking().AnyAsync(r => r.CorrespondenceId == corr.Id, cancellationToken))
        {
            throw new DomainRuleException("BR-ARCHIVE-DUP", "هذه المعاملة مؤرشفة مسبقاً في صندوق أرشيفي.");
        }

        var currentCount = await _db.CorrespondenceArchiveRecords.AsNoTracking().CountAsync(r => r.ArchiveBoxId == box.Id, cancellationToken);
        if (currentCount >= box.Capacity)
        {
            throw new DomainRuleException("BR-ARCHIVE-FULL", $"الصندوق {box.BoxNumber} مكتمل السعة ({box.Capacity}).");
        }

        var (activeYear, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var retentionExpiryYear = box.DisposalScheduledYearHijri;
        string? folderNote = null;
        if (req.ArchiveFolderId.HasValue)
        {
            var folder = await _db.ArchiveFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == req.ArchiveFolderId.Value, cancellationToken)
                ?? throw new NotFoundException(nameof(ArchiveFolder), req.ArchiveFolderId.Value);

            if (!folder.IsActive)
            {
                throw new DomainRuleException("BR-FOLDER-INACTIVE", "المجلد الموضوعي المختار غير نشط.");
            }
            if (!await HasFolderAccessAsync(folder.Id, requireRead: false, requireDeposit: true, requireExport: false, cancellationToken))
            {
                throw new ForbiddenAccessException("BR-FOLDER-ACL", "لا تملك صلاحية الإيداع داخل هذا المجلد الموضوعي.");
            }
            if (folder.DefaultRetentionYears > 0)
            {
                var folderExpiry = (short)(activeYear + folder.DefaultRetentionYears);
                retentionExpiryYear = Math.Min(box.DisposalScheduledYearHijri, folderExpiry);
            }

            folderNote = $" | المجلد الموضوعي: {folder.NameAr}";
        }

        var actorId = _currentUser.UserId ?? Guid.Empty;

        var record = new CorrespondenceArchiveRecord(corr.Id, box.Id, req.FileCode.Trim(), nowOffset.UtcDateTime, todayHijri, actorId, retentionExpiryYear, req.Notes, req.ArchiveFolderId);
        _db.CorrespondenceArchiveRecords.Add(record);

        corr.TransitionStatus(CorrespondenceStatus.Archived, nowOffset.UtcDateTime, actorId);
        _db.CorrespondenceHistoryEntries.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "أمين أرشيف", "Archive", $"تمت الأرشفة في الصندوق {box.BoxNumber} — الرف {box.ShelfLocation}{folderNote}"));
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("boxes/{boxId:guid}/correspondences")]
    [AuthorizePermission("Archive.Read")]
    public async Task<ActionResult<IReadOnlyList<BoxCorrespondenceDto>>> GetBoxCorrespondences(Guid boxId, CancellationToken cancellationToken)
    {
        var box = await _db.ArchiveBoxes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boxId, cancellationToken)
            ?? throw new NotFoundException(nameof(ArchiveBox), boxId);

        var visibleDepts = await GetVisibleDepartmentIdsAsync(cancellationToken);
        if (visibleDepts is not null && box.DepartmentId.HasValue && !visibleDepts.Contains(box.DepartmentId.Value))
        {
            throw new NotFoundException(nameof(ArchiveBox), boxId);
        }

        var visibleCorrQuery = (await _visibility.ApplyVisibilityFilterAsync(_db.Correspondences.AsNoTracking(), cancellationToken))
            .Select(c => c.Id);

        var rawRecords = await _db.CorrespondenceArchiveRecords
            .AsNoTracking()
            .Where(r => r.ArchiveBoxId == boxId && visibleCorrQuery.Contains(r.CorrespondenceId))
            .OrderBy(r => r.FileCode)
            .Select(r => new
            {
                r.ArchiveFolderId,
                Dto = new BoxCorrespondenceDto(
                    r.CorrespondenceId,
                    r.Correspondence.RegistryNumber,
                    r.Correspondence.Subject,
                    r.Correspondence.HijriYear,
                    r.FileCode,
                    new DateTimeOffset(r.ArchivedAtUtc, TimeSpan.Zero),
                    r.Correspondence.Attachments.Count(a => !a.IsDeleted),
                    r.RetentionExpiryHijriYear,
                    r.ArchiveFolder != null ? r.ArchiveFolder.NameAr : null)
            })
            .ToListAsync(cancellationToken);

        var records = new List<BoxCorrespondenceDto>(rawRecords.Count);
        foreach (var rec in rawRecords)
        {
            if (rec.ArchiveFolderId.HasValue &&
                !await HasFolderAccessAsync(rec.ArchiveFolderId.Value, requireRead: true, requireDeposit: false, requireExport: false, cancellationToken))
            {
                continue;
            }
            records.Add(rec.Dto);
        }

        return Ok(records);
    }

    [HttpGet("folders")]
    [AuthorizePermission("Archive.Read")]
    public async Task<ActionResult<IReadOnlyList<ArchiveFolderDto>>> GetFolders(CancellationToken cancellationToken)
    {
        var visibleDepts = await GetVisibleDepartmentIdsAsync(cancellationToken);
        var query = _db.ArchiveFolders.AsNoTracking();
        if (visibleDepts is not null)
        {
            query = query.Where(f => f.DepartmentId == null || visibleDepts.Contains(f.DepartmentId.Value));
        }

        var rawFolders = await query
            .OrderBy(f => f.Code)
            .Select(f => new ArchiveFolderDto(
                f.Id,
                f.ParentFolderId,
                f.Code,
                f.NameAr,
                f.DepartmentId,
                f.Department != null ? f.Department.NameAr : null,
                f.DefaultRetentionYears,
                _db.CorrespondenceArchiveRecords.Count(r => r.ArchiveFolderId == f.Id && !r.IsDeleted)))
            .ToListAsync(cancellationToken);

        var folders = new List<ArchiveFolderDto>(rawFolders.Count);
        foreach (var folder in rawFolders)
        {
            if (await HasFolderAccessAsync(folder.Id, requireRead: true, requireDeposit: false, requireExport: false, cancellationToken))
            {
                folders.Add(folder);
            }
        }

        return Ok(folders);
    }

    [HttpPost("folders")]
    [AuthorizePermission("Archive.Create")]
    public async Task<ActionResult<ArchiveFolderDto>> CreateFolder([FromBody] CreateArchiveFolderRequest req, CancellationToken cancellationToken)
    {
        var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var folder = new ArchiveFolder(req.ParentFolderId, req.Code, req.NameAr, req.DepartmentId, req.DefaultRetentionYears, nowOffset.UtcDateTime, _currentUser.UserId);
        _db.ArchiveFolders.Add(folder);
        await _db.SaveChangesAsync(cancellationToken);

        var deptName = req.DepartmentId.HasValue
            ? await _db.Departments.AsNoTracking().Where(d => d.Id == req.DepartmentId.Value).Select(d => d.NameAr).FirstOrDefaultAsync(cancellationToken)
            : null;
        return Created($"/api/archive/folders/{folder.Id}", new ArchiveFolderDto(
            folder.Id, folder.ParentFolderId, folder.Code, folder.NameAr, folder.DepartmentId, deptName, folder.DefaultRetentionYears, 0));
    }

    [HttpGet("folders/{folderId:guid}/correspondences")]
    [AuthorizePermission("Archive.Read")]
    public async Task<ActionResult<IReadOnlyList<BoxCorrespondenceDto>>> GetFolderCorrespondences(Guid folderId, CancellationToken cancellationToken)
    {
        var folder = await _db.ArchiveFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folderId, cancellationToken)
            ?? throw new NotFoundException(nameof(ArchiveFolder), folderId);

        if (!await HasFolderAccessAsync(folder.Id, requireRead: true, requireDeposit: false, requireExport: false, cancellationToken))
        {
            throw new ForbiddenAccessException("BR-FOLDER-ACL", "لا تملك صلاحية عرض محتويات هذا المجلد الموضوعي.");
        }

        var visibleCorrQuery = (await _visibility.ApplyVisibilityFilterAsync(_db.Correspondences.AsNoTracking(), cancellationToken))
            .Select(c => c.Id);

        var records = await _db.CorrespondenceArchiveRecords
            .AsNoTracking()
            .Where(r => r.ArchiveFolderId == folderId && visibleCorrQuery.Contains(r.CorrespondenceId))
            .OrderBy(r => r.FileCode)
            .Select(r => new BoxCorrespondenceDto(
                r.CorrespondenceId,
                r.Correspondence.RegistryNumber,
                r.Correspondence.Subject,
                r.Correspondence.HijriYear,
                r.FileCode,
                new DateTimeOffset(r.ArchivedAtUtc, TimeSpan.Zero),
                r.Correspondence.Attachments.Count(a => !a.IsDeleted),
                r.RetentionExpiryHijriYear,
                r.ArchiveFolder != null ? r.ArchiveFolder.NameAr : null))
            .ToListAsync(cancellationToken);

        return Ok(records);
    }

    [HttpPost("folders/{folderId:guid}/permissions")]
    [AuthorizePermission("Archive.Edit")]
    public async Task<IActionResult> AddFolderPermission(Guid folderId, [FromBody] FolderPermissionRequest req, CancellationToken cancellationToken)
    {
        if (!await _db.ArchiveFolders.AsNoTracking().AnyAsync(f => f.Id == folderId, cancellationToken))
        {
            throw new NotFoundException(nameof(ArchiveFolder), folderId);
        }

        if (req.UserId.HasValue == req.RoleTemplateId.HasValue)
        {
            throw new DomainRuleException("BR-FOLDER-PERM-TARGET", "يجب تحديد مستخدم أو قالب دور واحد فقط (لا كلاهما معاً ولا تركهما فارغين).");
        }

        if (req.UserId.HasValue && !await _db.Users.AsNoTracking().AnyAsync(u => u.Id == req.UserId.Value, cancellationToken))
        {
            throw new NotFoundException("User", req.UserId.Value);
        }

        if (req.RoleTemplateId.HasValue && !await _db.RoleTemplates.AsNoTracking().AnyAsync(r => r.Id == req.RoleTemplateId.Value, cancellationToken))
        {
            throw new NotFoundException("RoleTemplate", req.RoleTemplateId.Value);
        }

        var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        _db.FolderPermissions.Add(new FolderPermission(
            folderId, req.UserId, req.RoleTemplateId, req.CanRead, req.CanDeposit, req.CanExport, nowOffset.UtcDateTime, _currentUser.UserId));
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task<HashSet<Guid>?> GetVisibleDepartmentIdsAsync(CancellationToken ct)
    {
        var scope = (RlsScopeLevel)_currentUser.RlsScopeLevel;
        if (scope == RlsScopeLevel.AuthorityWide)
        {
            return null;
        }

        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        if (deptId == Guid.Empty) return [];

        if (scope != RlsScopeLevel.DepartmentAndChildren)
        {
            return [deptId];
        }

        var all = await _db.Departments.AsNoTracking()
            .Select(d => new { d.Id, d.ParentDepartmentId })
            .ToListAsync(ct);

        var set = new HashSet<Guid> { deptId };
        var added = true;
        while (added)
        {
            added = false;
            foreach (var d in all)
            {
                if (d.ParentDepartmentId.HasValue && set.Contains(d.ParentDepartmentId.Value) && set.Add(d.Id))
                {
                    added = true;
                }
            }
        }
        return set;
    }

    private async Task<bool> HasFolderAccessAsync(Guid folderId, bool requireRead, bool requireDeposit, bool requireExport, CancellationToken ct)
    {
        var acls = await _db.FolderPermissions
            .AsNoTracking()
            .Where(fp => fp.FolderId == folderId)
            .ToListAsync(ct);

        if (acls.Count == 0)
        {
            return true;
        }

        var userId = _currentUser.UserId ?? Guid.Empty;
        Guid? roleId = null;
        if (!string.IsNullOrWhiteSpace(_currentUser.RoleCode))
        {
            roleId = await _db.RoleTemplates.AsNoTracking()
                .Where(r => r.Code == _currentUser.RoleCode)
                .Select(r => (Guid?)r.Id)
                .FirstOrDefaultAsync(ct);
        }

        var matching = acls.Where(fp =>
            (fp.UserId.HasValue && fp.UserId.Value == userId) ||
            (roleId.HasValue && fp.RoleTemplateId.HasValue && fp.RoleTemplateId.Value == roleId.Value));

        return matching.Any(fp =>
            (!requireRead || fp.CanRead) &&
            (!requireDeposit || fp.CanDeposit) &&
            (!requireExport || fp.CanExport));
    }
}
