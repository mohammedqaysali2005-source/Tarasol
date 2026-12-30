using Tarasol.Domain.Enums;

namespace Tarasol.Application.Common.Interfaces;

public interface IStagingBatchService
{
    Task<StagingBatchDto> CreateBatchAsync(string? scannerDeviceName, AttachmentScanMode scanMode, CancellationToken cancellationToken = default);
    Task<StagingBatchPageDto> AddPageAsync(Guid batchId, Stream content, string fileName, string contentType, int dpiResolution, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StagingBatchDto>> ListOpenBatchesAsync(CancellationToken cancellationToken = default);
    Task<StagingBatchDetailDto> GetBatchDetailAsync(Guid batchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> CommitToCorrespondenceAsync(Guid batchId, Guid correspondenceId, bool markFirstAsPrimary, CancellationToken cancellationToken = default);
    Task DiscardBatchAsync(Guid batchId, CancellationToken cancellationToken = default);
}

public sealed record StagingBatchDto(
    Guid Id,
    string BatchCode,
    string? ScannerDeviceName,
    AttachmentScanMode ScanMode,
    int PageCount,
    string StatusAr,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record StagingBatchPageDto(
    Guid Id,
    int PageOrder,
    string FileName,
    string MimeType,
    long SizeBytes,
    string Sha256Hash,
    int DpiResolution);

public sealed record StagingBatchDetailDto(
    StagingBatchDto Batch,
    IReadOnlyList<StagingBatchPageDto> Pages);
