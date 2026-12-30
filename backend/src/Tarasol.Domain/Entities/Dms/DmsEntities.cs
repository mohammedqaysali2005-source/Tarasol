using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;

namespace Tarasol.Domain.Entities.Dms;

public class ArchiveBox : AuditableEntity
{
    private readonly List<CorrespondenceArchiveRecord> _records = [];

    protected ArchiveBox() { }

    public ArchiveBox(
        string boxNumber,
        string titleAr,
        short hijriYear,
        Guid? departmentId,
        string shelfLocation,
        string? aisleCode,
        string? rackCode,
        int capacity,
        int retentionYears,
        DateTime utcNow,
        Guid? actorUserId)
    {
        BoxNumber = boxNumber.Trim().ToUpperInvariant();
        TitleAr = titleAr.Trim();
        HijriYear = hijriYear;
        DepartmentId = departmentId;
        ShelfLocation = shelfLocation.Trim();
        AisleCode = aisleCode?.Trim();
        RackCode = rackCode?.Trim();
        Capacity = capacity;
        RetentionYears = retentionYears;
        DisposalScheduledYearHijri = (short)(hijriYear + retentionYears);
        StatusAr = "نشط";
        MarkCreated(utcNow, actorUserId);
    }

    public string BoxNumber { get; private set; } = string.Empty;
    public string TitleAr { get; private set; } = string.Empty;
    public short HijriYear { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public string ShelfLocation { get; private set; } = string.Empty;
    public string? AisleCode { get; private set; }
    public string? RackCode { get; private set; }
    public int Capacity { get; private set; }
    public int RetentionYears { get; private set; }
    public short DisposalScheduledYearHijri { get; private set; }
    public string StatusAr { get; private set; } = "نشط";
    public string? Notes { get; private set; }

    public IReadOnlyCollection<CorrespondenceArchiveRecord> Records => _records;
}

public class CorrespondenceArchiveRecord : AuditableEntity
{
    protected CorrespondenceArchiveRecord() { }

    public CorrespondenceArchiveRecord(
        Guid correspondenceId,
        Guid archiveBoxId,
        string fileCode,
        DateTime archivedAtUtc,
        string archivedHijriDate,
        Guid archivedByUserId,
        short retentionExpiryHijriYear,
        string? notes,
        Guid? archiveFolderId = null)
    {
        CorrespondenceId = correspondenceId;
        ArchiveBoxId = archiveBoxId;
        ArchiveFolderId = archiveFolderId;
        FileCode = fileCode.Trim().ToUpperInvariant();
        ArchivedAtUtc = archivedAtUtc;
        ArchivedHijriDate = archivedHijriDate;
        ArchivedByUserId = archivedByUserId;
        RetentionExpiryHijriYear = retentionExpiryHijriYear;
        Notes = notes?.Trim();
        MarkCreated(archivedAtUtc, archivedByUserId);
    }

    public Guid CorrespondenceId { get; private set; }
    public Guid ArchiveBoxId { get; private set; }
    public Guid? ArchiveFolderId { get; private set; }
    public string FileCode { get; private set; } = string.Empty;
    public DateTime ArchivedAtUtc { get; private set; }
    public string ArchivedHijriDate { get; private set; } = string.Empty;
    public Guid ArchivedByUserId { get; private set; }
    public short RetentionExpiryHijriYear { get; private set; }
    public bool IsDisposed { get; private set; }
    public DateTime? DisposedAtUtc { get; private set; }
    public string? DisposalMinutesNumber { get; private set; }
    public string? Notes { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;
    public ArchiveBox ArchiveBox { get; private set; } = null!;
    public ArchiveFolder? ArchiveFolder { get; private set; }
}

public class StagingBatch : AuditableEntity
{
    private readonly List<StagingBatchPage> _pages = [];

    protected StagingBatch() { }

    public StagingBatch(
        string batchCode,
        Guid ownerUserId,
        Guid departmentId,
        string? scannerDeviceName,
        AttachmentScanMode scanMode,
        DateTime expiresAtUtc,
        DateTime utcNow)
    {
        BatchCode = batchCode.Trim().ToUpperInvariant();
        OwnerUserId = ownerUserId;
        DepartmentId = departmentId;
        ScannerDeviceName = scannerDeviceName?.Trim();
        ScanMode = scanMode;
        ExpiresAtUtc = expiresAtUtc;
        StatusAr = "مفتوحة";
        MarkCreated(utcNow, ownerUserId);
    }

    public string BatchCode { get; private set; } = string.Empty;
    public Guid OwnerUserId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public string? ScannerDeviceName { get; private set; }
    public AttachmentScanMode ScanMode { get; private set; }
    public int PageCount { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public string StatusAr { get; private set; } = "مفتوحة";
    public Guid? CommittedCorrespondenceId { get; private set; }

    public IReadOnlyCollection<StagingBatchPage> Pages => _pages;

    public void UpdatePageCount(int count, DateTime utcNow, Guid actorUserId)
    {
        PageCount = count;
        MarkUpdated(utcNow, actorUserId);
    }

    public void Commit(Guid correspondenceId, DateTime utcNow, Guid actorUserId)
    {
        CommittedCorrespondenceId = correspondenceId;
        StatusAr = "مربوطة";
        MarkUpdated(utcNow, actorUserId);
    }
}

public class StagingBatchPage : AppendOnlyEntity
{
    protected StagingBatchPage() { }

    public StagingBatchPage(
        Guid stagingBatchId,
        int pageOrder,
        string storageRelativePath,
        string fileName,
        string mimeType,
        long sizeBytes,
        string sha256Hash,
        int dpiResolution,
        DateTime createdAtUtc)
    {
        StagingBatchId = stagingBatchId;
        PageOrder = pageOrder;
        StorageRelativePath = storageRelativePath;
        FileName = fileName;
        MimeType = mimeType;
        SizeBytes = sizeBytes;
        Sha256Hash = sha256Hash;
        DpiResolution = dpiResolution;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid StagingBatchId { get; private set; }
    public int PageOrder { get; private set; }
    public string StorageRelativePath { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string MimeType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256Hash { get; private set; } = string.Empty;
    public int DpiResolution { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public StagingBatch StagingBatch { get; private set; } = null!;
}

public class Attachment : AuditableEntity
{
    protected Attachment() { }

    public Attachment(
        Guid id,
        Guid correspondenceId,
        string originalFileName,
        string storedRelativePath,
        string mimeType,
        string fileExtension,
        long sizeBytes,
        string sha256Hash,
        string encryptionKeyVersion,
        int pageCount,
        AttachmentScanMode scanMode,
        bool isPrimaryDocument,
        Guid uploadedByUserId,
        DateTime uploadedAtUtc,
        int versionNumber = 1)
    {
        Id = id;
        CorrespondenceId = correspondenceId;
        OriginalFileName = originalFileName.Trim();
        StoredRelativePath = storedRelativePath;
        MimeType = mimeType;
        FileExtension = fileExtension.ToLowerInvariant();
        SizeBytes = sizeBytes;
        Sha256Hash = sha256Hash.ToUpperInvariant();
        EncryptionKeyVersion = encryptionKeyVersion;
        PageCount = pageCount;
        ScanMode = scanMode;
        IsPrimaryDocument = isPrimaryDocument;
        UploadedByUserId = uploadedByUserId;
        UploadedAtUtc = uploadedAtUtc;
        VersionNumber = versionNumber;
        MarkCreated(uploadedAtUtc, uploadedByUserId);
    }

    public Guid CorrespondenceId { get; private set; }
    public string OriginalFileName { get; private set; } = string.Empty;
    public string StoredRelativePath { get; private set; } = string.Empty;
    public string MimeType { get; private set; } = string.Empty;
    public string FileExtension { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256Hash { get; private set; } = string.Empty;
    public string EncryptionKeyVersion { get; private set; } = "v1";
    public int PageCount { get; private set; }
    public AttachmentScanMode ScanMode { get; private set; }
    public bool IsPrimaryDocument { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public DateTime UploadedAtUtc { get; private set; }
    public int VersionNumber { get; private set; }
    public bool IsSignedImmutable { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;

    public void MarkSignedImmutable(DateTime utcNow, Guid actorUserId)
    {
        IsSignedImmutable = true;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class ArchiveFolder : AuditableEntity
{
    private readonly List<FolderPermission> _permissions = [];
    private readonly List<ArchiveFolder> _subFolders = [];

    protected ArchiveFolder() { }

    public ArchiveFolder(
        Guid? parentFolderId,
        string code,
        string nameAr,
        Guid? departmentId,
        int defaultRetentionYears,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        ParentFolderId = parentFolderId;
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        DepartmentId = departmentId;
        DefaultRetentionYears = Math.Max(1, defaultRetentionYears);
        IsActive = true;
        MarkCreated(utcNow, actorUserId);
    }

    public Guid? ParentFolderId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public Guid? DepartmentId { get; private set; }
    public int DefaultRetentionYears { get; private set; } = 10;
    public bool IsActive { get; private set; } = true;

    public ArchiveFolder? ParentFolder { get; private set; }
    public Department? Department { get; private set; }
    public IReadOnlyCollection<ArchiveFolder> SubFolders => _subFolders;
    public IReadOnlyCollection<FolderPermission> Permissions => _permissions;
}

public class FolderPermission : AuditableEntity
{
    protected FolderPermission() { }

    public FolderPermission(
        Guid folderId,
        Guid? userId,
        Guid? roleTemplateId,
        bool canRead,
        bool canDeposit,
        bool canExport,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        FolderId = folderId;
        UserId = userId;
        RoleTemplateId = roleTemplateId;
        CanRead = canRead;
        CanDeposit = canDeposit;
        CanExport = canExport;
        MarkCreated(utcNow, actorUserId);
    }

    public Guid FolderId { get; private set; }
    public Guid? UserId { get; private set; }
    public Guid? RoleTemplateId { get; private set; }
    public bool CanRead { get; private set; }
    public bool CanDeposit { get; private set; }
    public bool CanExport { get; private set; }

    public ArchiveFolder Folder { get; private set; } = null!;
}
