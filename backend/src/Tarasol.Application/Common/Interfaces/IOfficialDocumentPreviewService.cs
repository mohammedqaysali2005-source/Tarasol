namespace Tarasol.Application.Common.Interfaces;

public sealed record LetterTemplatePreviewRequest(
    string? NameAr,
    string? BodyTemplate,
    string? FooterText,
    bool ShowBarcodeByDefault = true,
    bool RequiresOfficialSeal = false);

public sealed record ReportPreviewRequest(
    string? TitleAr,
    string? DescriptionAr,
    string? PageOrientation,
    bool UseAuthorityLetterhead,
    string? CustomSubtitleAr,
    string? ColumnsConfigJson,
    string? SignOffBlocksJson);

public interface IOfficialDocumentPreviewService
{
    Task<byte[]> RenderBrandingPreviewPngAsync(UpdateAuthorityBrandingRequest? draft, CancellationToken cancellationToken = default);
    Task<byte[]> RenderLetterTemplatePreviewPngAsync(LetterTemplatePreviewRequest draft, CancellationToken cancellationToken = default);
    Task<byte[]> RenderReportPreviewPngAsync(string reportCode, ReportPreviewRequest? draft, CancellationToken cancellationToken = default);
}
