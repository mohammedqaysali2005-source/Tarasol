namespace Tarasol.Application.Common.Interfaces;

public sealed record AuthorityBrandingDto(
    string CountryHeaderLine1,
    string AuthorityNameAr,
    string AuthorityShortNameAr,
    string SubUnitHeaderAr,
    string LeftHeaderTemplateAr,
    string FooterAddressLineAr,
    string FooterContactLineAr,
    string WatermarkPatternTemplate,
    string PrimaryColorHex,
    string DeepColorHex,
    string AccentGoldHex,
    bool ShowEmblemInLetterhead,
    bool ShowDividerLine,
    bool HasCustomLogo,
    string? LogoMimeType,
    string LogoETag,
    string LogoUrl,
    string MinistryHeaderLineAr = "الجهة الخارجية (أ)",
    string CountryHeaderEn = "Electronic Administration System",
    string MinistryHeaderEn = "",
    string AuthorityNameEn = "Tarasol Correspondence Management System",
    int LogoHeightMm = 29,
    double WatermarkLogoOpacity = 0.05d,
    bool ShowWatermarkLogo = true);

public sealed record UpdateAuthorityBrandingRequest(
    string CountryHeaderLine1,
    string AuthorityNameAr,
    string AuthorityShortNameAr,
    string SubUnitHeaderAr,
    string LeftHeaderTemplateAr,
    string FooterAddressLineAr,
    string FooterContactLineAr,
    string WatermarkPatternTemplate,
    string PrimaryColorHex,
    string DeepColorHex,
    string AccentGoldHex,
    bool ShowEmblemInLetterhead,
    bool ShowDividerLine,
    string? MinistryHeaderLineAr = null,
    string? CountryHeaderEn = null,
    string? MinistryHeaderEn = null,
    string? AuthorityNameEn = null,
    int? LogoHeightMm = null,
    double? WatermarkLogoOpacity = null,
    bool? ShowWatermarkLogo = null);

public sealed record BrandingLogoResult(
    byte[] Content,
    string ContentType,
    string ETag,
    bool IsCustom);

public interface IAuthorityBrandingService
{
    Task<AuthorityBrandingDto> GetBrandingAsync(CancellationToken cancellationToken = default);
    Task<BrandingLogoResult> GetLogoAsync(CancellationToken cancellationToken = default);
    Task<AuthorityBrandingDto> UpdateBrandingAsync(UpdateAuthorityBrandingRequest request, CancellationToken cancellationToken = default);
    Task<AuthorityBrandingDto> ResetBrandingAsync(CancellationToken cancellationToken = default);
    Task<AuthorityBrandingDto> UploadLogoAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default);
    Task<AuthorityBrandingDto> ResetLogoAsync(CancellationToken cancellationToken = default);
}

public sealed record ReportColumnConfigDto(
    string Key,
    string LabelAr,
    bool Visible = true,
    int Order = 0,
    float WidthWeight = 1f);

public sealed record ReportSignOffBlockDto(
    string TitleAr,
    string? SubtitleAr = null);
