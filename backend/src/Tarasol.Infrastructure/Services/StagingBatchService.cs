using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Storage;

namespace Tarasol.Infrastructure.Services;

public sealed class StagingBatchService : IStagingBatchService
{
    private readonly TarasolDbContext _db;
    private readonly IFileVaultService _vault;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly IHijriClockService _hijriClock;
    private readonly string _stagingRoot;

    public StagingBatchService(
        TarasolDbContext db,
        IFileVaultService vault,
        IServerClock clock,
        ICurrentUserService currentUser,
        ICorrespondenceVisibilityFilter visibility,
        IHijriClockService hijriClock,
        IConfiguration configuration)
    {
        _db = db;
        _vault = vault;
        _clock = clock;
        _currentUser = currentUser;
        _visibility = visibility;
        _hijriClock = hijriClock;

        var configured = configuration["Vault:StagingRootPath"];
        _stagingRoot = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AppContext.BaseDirectory, "AppData", "Staging")
            : configured;
        Directory.CreateDirectory(_stagingRoot);
    }

    public async Task<StagingBatchDto> CreateBatchAsync(string? scannerDeviceName, AttachmentScanMode scanMode, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        var utcNow = _clock.UtcNow.UtcDateTime;
        var code = $"STG-{utcNow:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";

        var batch = new StagingBatch(code, userId, deptId, scannerDeviceName, scanMode, utcNow.AddHours(24), utcNow);
        _db.StagingBatches.Add(batch);
        await _db.SaveChangesAsync(cancellationToken);

        return MapBatch(batch);
    }

    public async Task<StagingBatchPageDto> AddPageAsync(
        Guid batchId,
        Stream content,
        string fileName,
        string contentType,
        int dpiResolution,
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var batch = await _db.StagingBatches
            .Include(b => b.Pages)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.OwnerUserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(StagingBatch), batchId);

        var utcNow = _clock.UtcNow.UtcDateTime;
        if (batch.StatusAr != "مفتوحة" || batch.ExpiresAtUtc <= utcNow)
        {
            throw new DomainRuleException("BR-STAGE-CLOSED", "هذه الدفعة مربوطة أو منتهية الصلاحية ولا تقبل صفحات جديدة.");
        }

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();
        if (bytes.Length == 0)
        {
            throw new DomainRuleException("BR-FILE-EMPTY", "الملف الممسوح فارغ.");
        }
        if (bytes.Length > 25L * 1024 * 1024)
        {
            throw new DomainRuleException("BR-FILE-SIZE", "تجاوز حجم الصفحة الحد الأقصى المسموح به (25 ميجابايت).");
        }

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        EncryptedFileVaultService.ValidateMagicBytes(bytes, ext);

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes));
        var nextOrder = batch.Pages.Count == 0 ? 1 : batch.Pages.Max(p => p.PageOrder) + 1;
        var relPath = Path.Combine(batch.Id.ToString("N"), $"{nextOrder:D3}{ext}");
        var fullPath = ResolveSafeStagingPath(relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);

        var page = new StagingBatchPage(batch.Id, nextOrder, relPath.Replace('\\', '/'), fileName, contentType, bytes.LongLength, sha256, dpiResolution, utcNow);
        _db.StagingBatchPages.Add(page);
        batch.UpdatePageCount(batch.Pages.Count + 1, utcNow, userId);
        await _db.SaveChangesAsync(cancellationToken);

        return new StagingBatchPageDto(page.Id, page.PageOrder, page.FileName, page.MimeType, page.SizeBytes, page.Sha256Hash, page.DpiResolution);
    }

    public async Task<IReadOnlyList<StagingBatchDto>> ListOpenBatchesAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var utcNow = _clock.UtcNow.UtcDateTime;

        var items = await _db.StagingBatches
            .AsNoTracking()
            .Where(b => b.OwnerUserId == userId && b.StatusAr == "مفتوحة" && b.ExpiresAtUtc > utcNow)
            .OrderByDescending(b => b.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return items.Select(MapBatch).ToList();
    }

    public async Task<StagingBatchDetailDto> GetBatchDetailAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var batch = await _db.StagingBatches
            .AsNoTracking()
            .Include(b => b.Pages)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.OwnerUserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(StagingBatch), batchId);

        var pages = batch.Pages
            .OrderBy(p => p.PageOrder)
            .Select(p => new StagingBatchPageDto(p.Id, p.PageOrder, p.FileName, p.MimeType, p.SizeBytes, p.Sha256Hash, p.DpiResolution))
            .ToList();

        return new StagingBatchDetailDto(MapBatch(batch), pages);
    }

    public async Task<IReadOnlyList<Guid>> CommitToCorrespondenceAsync(Guid batchId, Guid correspondenceId, bool markFirstAsPrimary, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var corrState = await _db.Correspondences.AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new { c.Status, c.IsRoutingLocked })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);
        if (corrState.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVE-IMMUTABLE", "لا يمكن ضم مرفقات لمعاملة مؤرشفة أو مغلقة.");
        }
        if (corrState.IsRoutingLocked)
        {
            throw new DomainRuleException("BR-LOCKED", "المعاملة مقفلة حالياً ولا تقبل ضم المرفقات.");
        }

        var batch = await _db.StagingBatches
            .Include(b => b.Pages)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.OwnerUserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(StagingBatch), batchId);

        if (batch.StatusAr != "مفتوحة" || batch.ExpiresAtUtc <= _clock.UtcNow.UtcDateTime)
        {
            throw new DomainRuleException("BR-STAGE-CLOSED", "هذه الدفعة مربوطة مسبقاً أو منتهية الصلاحية.");
        }

        if (batch.Pages.Count == 0)
        {
            throw new DomainRuleException("BR-STAGE-EMPTY", "لا توجد صفحات ممسوحة في الدفعة لربطها.");
        }

        var (activeYear, hijriNowStr, utcOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var parsedHijri = OfficialHijriDate.Parse(hijriNowStr);
        var attachmentIds = new List<Guid>(batch.Pages.Count);
        var isFirst = true;

        foreach (var page in batch.Pages.OrderBy(p => p.PageOrder))
        {
            var fullStagePath = ResolveSafeStagingPath(page.StorageRelativePath);
            if (!File.Exists(fullStagePath))
            {
                throw new DomainRuleException("BR-STAGE-MISSING", $"ملف الصفحة المؤقتة ({page.FileName}) غير موجود.");
            }

            var actualPageCount = 1;
            var ext = Path.GetExtension(page.FileName).ToLowerInvariant();
            if (ext == ".pdf" && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
            {
                try
                {
                    var pdfBytes = await File.ReadAllBytesAsync(fullStagePath, cancellationToken);
                    actualPageCount = Math.Max(1, PDFtoImage.Conversion.GetPageCount(pdfBytes));
                }
                catch
                {
                    actualPageCount = 1;
                }
            }

            var attId = Guid.NewGuid();
            await using var fs = new FileStream(fullStagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var stored = await _vault.SaveEncryptedAsync(fs, page.FileName, page.MimeType, activeYear, parsedHijri.Month, attId, cancellationToken);

            var att = new Attachment(
                attId,
                correspondenceId,
                page.FileName,
                stored.StoragePath,
                page.MimeType,
                Path.GetExtension(page.FileName),
                stored.FileSizeBytes,
                stored.Sha256Hash,
                stored.EncryptionKeyVersion,
                actualPageCount,
                batch.ScanMode,
                markFirstAsPrimary && isFirst,
                userId,
                utcOffset.UtcDateTime);

            _db.Attachments.Add(att);
            attachmentIds.Add(att.Id);
            isFirst = false;
        }

        batch.Commit(correspondenceId, utcOffset.UtcDateTime, userId);
        await _db.SaveChangesAsync(cancellationToken);

        // Clean up temp staging folder
        var batchDir = ResolveSafeStagingPath(batch.Id.ToString("N"));
        if (Directory.Exists(batchDir))
        {
            Directory.Delete(batchDir, recursive: true);
        }

        return attachmentIds;
    }

    public async Task DiscardBatchAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var batch = await _db.StagingBatches
            .FirstOrDefaultAsync(b => b.Id == batchId && b.OwnerUserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(StagingBatch), batchId);

        if (batch.StatusAr == "مربوطة")
        {
            throw new DomainRuleException("BR-STAGE-COMMITTED", "لا يمكن حذف دفعة تجهيز مربوطة بمعاملة مسبقاً.");
        }

        batch.SoftDelete(_clock.UtcNow.UtcDateTime, userId);
        await _db.SaveChangesAsync(cancellationToken);

        var batchDir = ResolveSafeStagingPath(batch.Id.ToString("N"));
        if (Directory.Exists(batchDir))
        {
            Directory.Delete(batchDir, recursive: true);
        }
    }

    private string ResolveSafeStagingPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
            relativePath.Contains('\0') || relativePath.Contains(':'))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "مسار ملف التجهيز المؤقت غير صالح أمنياً.");
        }

        var sanitized = relativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var rootFull = Path.GetFullPath(_stagingRoot);
        var rootWithSep = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(rootFull, sanitized));
        if (!combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "مسار ملف التجهيز المؤقت غير صالح أمنياً.");
        }

        return combined;
    }

    private static StagingBatchDto MapBatch(StagingBatch b) => new(
        b.Id,
        b.BatchCode,
        b.ScannerDeviceName,
        b.ScanMode,
        b.PageCount,
        b.StatusAr,
        new DateTimeOffset(b.ExpiresAtUtc, TimeSpan.Zero),
        b.CreatedAtUtc);
}
