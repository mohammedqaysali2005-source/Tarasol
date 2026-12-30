namespace Tarasol.Application.Common.Interfaces;

/// <summary>
/// مصدر التوقيت المركزي الوحيد في النظام (UTC) — يمنع الاعتماد على ساعة جهاز العميل (BR-08).
/// </summary>
public interface IServerClock
{
    DateTimeOffset UtcNow { get; }
}

public interface ICurrentUserService
{
    Guid? UserId { get; }
    Guid? SessionId { get; }
    Guid? EmployeeId { get; }
    Guid? DepartmentId { get; }
    Guid? SectionId { get; }
    string? Username { get; }
    string? RoleCode { get; }
    bool IsAdminApp { get; }
    byte RlsScopeLevel { get; }
    byte ClearanceLevel { get; }
    bool MustChangePassword { get; }
    string? IpAddress { get; }
    bool IsAuthenticated { get; }
    string? ForensicTraceCode => null;
}

public interface IPasswordHasher
{
    (string Hash, byte[] Salt) HashPassword(string password);
    bool VerifyPassword(string password, string storedHash, byte[] storedSalt);
}

public interface IJwtTokenService
{
    string GenerateAccessToken(JwtUserClaims claims);
    (string RawRefreshToken, string RefreshTokenHash) GenerateRefreshToken();
    string HashRefreshToken(string rawRefreshToken);
}

public sealed record JwtUserClaims(
    Guid UserId,
    Guid SessionId,
    Guid EmployeeId,
    Guid DepartmentId,
    Guid SectionId,
    string Username,
    string RoleCode,
    bool IsAdminApp,
    byte RlsScopeLevel,
    byte ClearanceLevel,
    bool MustChangePassword,
    string ForensicTraceCode = "");

public interface IApplicationDbContext
{
    IQueryable<TEntity> Query<TEntity>() where TEntity : class;
    IQueryable<TEntity> Track<TEntity>() where TEntity : class;
    void Add<TEntity>(TEntity entity) where TEntity : class;
    void AddRange<TEntity>(IEnumerable<TEntity> entities) where TEntity : class;
    void Remove<TEntity>(TEntity entity) where TEntity : class;
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IDapperReadDbConnection
{
    Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default);
    Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default);
    Task<T> ExecuteScalarAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default);
}

public interface IFileVaultService
{
    Task<StoredFileResult> SaveEncryptedAsync(
        Stream content,
        string originalFileName,
        string contentType,
        short hijriYear,
        int hijriMonth,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenDecryptedStreamAsync(
        string storagePath,
        string expectedSha256,
        Guid attachmentId,
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    Task DeletePhysicalIfTempAsync(string tempPath, CancellationToken cancellationToken = default);

    Task<StoredFileResult> SaveAuxiliaryEncryptedAsync(
        byte[] plainBytes,
        string relativeFolder,
        string fileKey,
        CancellationToken cancellationToken = default);

    Task<byte[]> ReadAuxiliaryDecryptedAsync(
        string storagePath,
        string expectedSha256,
        CancellationToken cancellationToken = default);
}

public sealed record StoredFileResult(
    string StoragePath,
    string Sha256Hash,
    long FileSizeBytes,
    string EncryptionKeyVersion);

public interface IReportGenerator
{
    Task<GeneratedReportResult> GenerateAsync(
        string reportCode,
        ReportOutputFormat format,
        ReportFilterRequest filters,
        CancellationToken cancellationToken = default);
}

public enum ReportOutputFormat : byte
{
    Pdf = 1,
    Excel = 2,
    ThermalZpl = 3,
    Docx = 4
}

public sealed record ReportFilterRequest(
    short? HijriYear = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    byte? DirectionType = null,
    byte? ConfidentialityLevel = null,
    byte? PriorityLevel = null,
    byte? Status = null,
    Guid? DepartmentId = null,
    Guid? SectionId = null,
    Guid? ExternalEntityId = null,
    Guid? CorrespondenceId = null,
    Guid? BatchId = null,
    Guid? FolderId = null,
    Guid? BoxId = null,
    Guid? LetterTemplateId = null,
    string? LetterBody = null,
    int? ExpiringWithinDays = null,
    string? LabelSize = null,
    string? RecipientTitleAr = null,
    string? LetterSubjectAr = null,
    string? SignatureFooterAr = null,
    string? CustomRightHeader = null,
    string? CustomLeftHeader = null,
    bool? ShowQrAndBarcode = null,
    string? AttachmentScope = null,
    string? CustomFooterText = null,
    bool CleanOfficialDelivery = false,
    IReadOnlyList<string>? RegistryNumbers = null);

public sealed record GeneratedReportResult(
    byte[] Content,
    string ContentType,
    string FileName);

public interface IBarcodeGenerator
{
    byte[] GenerateCode128Png(string value, int width = 320, int height = 90);
    byte[] GenerateQrPng(string payload, int pixelsPerModule = 8);
    string GenerateSignedQrPayload(string registryNumber, short hijriYear, DateTimeOffset serverUtc);
    bool VerifySignedQrPayload(string payload, out string registryNumber, out short hijriYear);
    string RenderZplLabel(ZplLabelRequest request);
}

public sealed record ZplLabelRequest(
    string SizeCode,
    string RegistryNumber,
    string Subject,
    string HijriDateText,
    string GregorianDateText,
    string SignedQrPayload,
    string DepartmentName,
    string? CustomZplTemplate = null,
    string? AuthorityShortName = null);

public interface INotificationBroadcaster
{
    Task BroadcastToUserAsync(Guid userId, string eventName, object payload, CancellationToken cancellationToken = default);
    Task BroadcastToDepartmentAsync(Guid departmentId, string eventName, object payload, CancellationToken cancellationToken = default);
    Task BroadcastToSectionAsync(Guid sectionId, string eventName, object payload, CancellationToken cancellationToken = default);
    Task BroadcastToItAdminsAsync(string eventName, object payload, CancellationToken cancellationToken = default);
    Task BroadcastToAllAsync(string eventName, object payload, CancellationToken cancellationToken = default)
        => BroadcastToItAdminsAsync(eventName, payload, cancellationToken);
}

public interface IBackupRunnerService
{
    Task<BackupRunSummary> RunUnifiedBackupAsync(string jobType, Guid? triggeredByUserId, CancellationToken cancellationToken = default);
}

public sealed record BackupRunSummary(
    Guid BackupJobRunId,
    string JobType,
    bool Succeeded,
    bool VerifyOnlyPassed,
    string DbBackupPath,
    string VaultSnapshotPath,
    long TotalSizeBytes,
    string? ErrorMessage);
