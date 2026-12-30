namespace Tarasol.Application.Common.Interfaces;

public sealed record DlpWatermarkPolicyDto(
    string WatermarkMode,
    double GridTileOpacity,
    string WatermarkGridDensity,
    int GridCols,
    int GridRows);

public sealed record StampedDocumentResult(
    byte[] Content,
    string ContentType,
    string OriginalSha256,
    string DeliveredSha256,
    string TraceEventCode,
    string ForensicTraceCode);

public interface IForensicWatermarkService
{
    Task<DlpWatermarkPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default);

    string FormatUserStampText(
        string forensicTraceCode,
        string? fullNameAr,
        string hijriDateText,
        string? eventCode,
        DlpWatermarkPolicyDto policy);

    byte[] RenderWatermarkGridTilePng(
        string stampText,
        DlpWatermarkPolicyDto policy,
        int pageWidthPt = 595,
        int pageHeightPt = 842);

    Task<StampedDocumentResult> StampAttachmentAsync(
        byte[] decryptedOriginalBytes,
        string fileName,
        string mimeType,
        string originalSha256,
        string traceEventCode,
        string forensicTraceCode,
        string? fullNameAr,
        string hijriDateText,
        CancellationToken cancellationToken = default);
}
