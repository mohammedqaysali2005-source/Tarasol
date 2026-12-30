using Tarasol.Domain.Common;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Entities.Config;

public class SystemSetting : AuditableEntity
{
    protected SystemSetting() { }

    public SystemSetting(
        string key,
        string category,
        string value,
        string dataType,
        string descriptionAr,
        bool isSensitive = false,
        bool isEditableByAdmin = true,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Key = key.Trim();
        Category = category.Trim();
        Value = value;
        DataType = dataType.Trim();
        DescriptionAr = descriptionAr.Trim();
        IsSensitive = isSensitive;
        IsEditableByAdmin = isEditableByAdmin;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Key { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public string DataType { get; private set; } = "string";
    public string DescriptionAr { get; private set; } = string.Empty;
    public bool IsSensitive { get; private set; }
    public bool IsEditableByAdmin { get; private set; }

    public void UpdateValue(string newValue, DateTime utcNow, Guid actorUserId)
    {
        Value = newValue;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class HijriAdjustmentRule : AuditableEntity
{
    protected HijriAdjustmentRule() { }

    public HijriAdjustmentRule(short hijriYear, byte hijriMonth, short offsetDays, string reasonAr, DateTime effectiveFromUtc, Guid? approvedByUserId)
    {
        if (hijriMonth < 1 || hijriMonth > 12)
        {
            throw new Exceptions.DomainRuleException("BR-HIJRI-MONTH", "رقم الشهر الهجري يجب أن يكون بين 1 و 12.");
        }

        if (offsetDays < -2 || offsetDays > 2)
        {
            throw new Exceptions.DomainRuleException("BR-HIJRI-OFFSET", "إزاحة التقويم الهجري محصورة بين -2 و +2 يوم.");
        }

        HijriYear = hijriYear;
        HijriMonth = hijriMonth;
        OffsetDays = offsetDays;
        ReasonAr = reasonAr.Trim();
        EffectiveFromUtc = effectiveFromUtc;
        ApprovedByUserId = approvedByUserId;
        MarkCreated(effectiveFromUtc, approvedByUserId);
    }

    public short HijriYear { get; private set; }
    public byte HijriMonth { get; private set; }
    public short OffsetDays { get; private set; }
    public string ReasonAr { get; private set; } = string.Empty;
    public DateTime EffectiveFromUtc { get; private set; }
    public Guid? ApprovedByUserId { get; private set; }

    public void UpdateOffset(short offsetDays, string reasonAr, DateTime utcNow, Guid actorUserId)
    {
        if (offsetDays < -2 || offsetDays > 2)
        {
            throw new Exceptions.DomainRuleException("BR-HIJRI-OFFSET", "إزاحة التقويم الهجري محصورة بين -2 و +2 يوم.");
        }

        OffsetDays = offsetDays;
        ReasonAr = reasonAr.Trim();
        ApprovedByUserId = actorUserId;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class OfficialHoliday : AuditableEntity
{
    protected OfficialHoliday() { }

    public OfficialHoliday(
        string nameAr,
        DateOnly holidayDateGregorian,
        string hijriDateString,
        short hijriYear,
        bool isRecurringYearly,
        string? notes = null,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        NameAr = nameAr.Trim();
        HolidayDateGregorian = holidayDateGregorian;
        HijriDateString = hijriDateString.Trim();
        HijriYear = hijriYear;
        IsRecurringYearly = isRecurringYearly;
        Notes = notes?.Trim();
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string NameAr { get; private set; } = string.Empty;
    public DateOnly HolidayDateGregorian { get; private set; }
    public string HijriDateString { get; private set; } = string.Empty;
    public short HijriYear { get; private set; }
    public bool IsRecurringYearly { get; private set; }
    public string? Notes { get; private set; }
}

public class SlaPolicy : AuditableEntity
{
    protected SlaPolicy() { }

    public SlaPolicy(
        PriorityLevel priority,
        CorrespondenceDirection? direction,
        int targetResponseWorkdays,
        int warningThresholdPercent,
        int escalationToManagerWorkdays,
        int escalationToExecutiveWorkdays,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Priority = priority;
        Direction = direction;
        TargetResponseWorkdays = targetResponseWorkdays;
        WarningThresholdPercent = warningThresholdPercent;
        EscalationToManagerWorkdays = escalationToManagerWorkdays;
        EscalationToExecutiveWorkdays = escalationToExecutiveWorkdays;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public PriorityLevel Priority { get; private set; }
    public CorrespondenceDirection? Direction { get; private set; }
    public int TargetResponseWorkdays { get; private set; }
    public int WarningThresholdPercent { get; private set; }
    public int EscalationToManagerWorkdays { get; private set; }
    public int EscalationToExecutiveWorkdays { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(
        int targetResponseWorkdays,
        int warningThresholdPercent,
        int escalationToManagerWorkdays,
        int escalationToExecutiveWorkdays,
        bool isActive,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        TargetResponseWorkdays = Math.Max(1, targetResponseWorkdays);
        WarningThresholdPercent = Math.Clamp(warningThresholdPercent, 10, 95);
        EscalationToManagerWorkdays = Math.Max(1, escalationToManagerWorkdays);
        EscalationToExecutiveWorkdays = Math.Max(EscalationToManagerWorkdays, escalationToExecutiveWorkdays);
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class ReferenceLookupItem : AuditableEntity
{
    protected ReferenceLookupItem() { }

    public ReferenceLookupItem(string category, string code, string nameAr, int displayOrder = 0, DateTime? nowUtc = null, Guid? actorUserId = null)
    {
        Category = category.Trim();
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        DisplayOrder = displayOrder;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Category { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string NameNormalized { get; private set; } = string.Empty;
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string category, string nameAr, int displayOrder, bool isActive, DateTime utcNow, Guid? actorUserId = null)
    {
        Category = category.Trim();
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        DisplayOrder = displayOrder;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class BarcodeLabelTemplate : AuditableEntity
{
    protected BarcodeLabelTemplate() { }

    public BarcodeLabelTemplate(string code, string nameAr, int widthMm, int heightMm, int dpi, string zplTemplate, bool isDefault, DateTime? nowUtc = null, Guid? actorUserId = null)
    {
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        WidthMm = widthMm;
        HeightMm = heightMm;
        Dpi = dpi;
        ZplTemplate = zplTemplate;
        IsDefault = isDefault;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public int WidthMm { get; private set; }
    public int HeightMm { get; private set; }
    public int Dpi { get; private set; }
    public string ZplTemplate { get; private set; } = string.Empty;
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string nameAr, int widthMm, int heightMm, int dpi, string zplTemplate, bool isDefault, bool isActive, DateTime utcNow, Guid? actorUserId = null)
    {
        if (string.IsNullOrWhiteSpace(nameAr))
            throw new DomainRuleException("LABEL_NAME_REQUIRED", "اسم قالب الملصق مطلوب.");
        if (widthMm is < 10 or > 300 || heightMm is < 10 or > 300)
            throw new DomainRuleException("LABEL_DIM_INVALID", "أبعاد الملصق يجب أن تكون بين 10 و300 مم.");
        if (dpi is < 100 or > 1200)
            throw new DomainRuleException("LABEL_DPI_INVALID", "دقة الطابعة يجب أن تكون بين 100 و1200 DPI.");
        if (string.IsNullOrWhiteSpace(zplTemplate))
            throw new DomainRuleException("LABEL_ZPL_REQUIRED", "نص ZPL لقالب الملصق مطلوب.");

        NameAr = nameAr.Trim();
        WidthMm = widthMm;
        HeightMm = heightMm;
        Dpi = dpi;
        ZplTemplate = zplTemplate;
        IsDefault = isDefault;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }

    public void SetDefault(bool isDefault, DateTime utcNow, Guid? actorUserId = null)
    {
        IsDefault = isDefault;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class LetterTemplate : AuditableEntity
{
    protected LetterTemplate() { }

    public LetterTemplate(
        string code,
        string nameAr,
        string categoryAr,
        string bodyTemplate,
        string? footerText,
        DateTime? nowUtc = null,
        Guid? actorUserId = null,
        string? defaultHeaderLinesJson = null,
        string? defaultFooterText = null,
        bool showBarcodeByDefault = true,
        bool requiresOfficialSeal = false)
    {
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        CategoryAr = categoryAr.Trim();
        BodyTemplate = bodyTemplate;
        FooterText = footerText?.Trim();
        DefaultHeaderLinesJson = string.IsNullOrWhiteSpace(defaultHeaderLinesJson) ? null : defaultHeaderLinesJson.Trim();
        DefaultFooterText = string.IsNullOrWhiteSpace(defaultFooterText) ? FooterText : defaultFooterText.Trim();
        ShowBarcodeByDefault = showBarcodeByDefault;
        RequiresOfficialSeal = requiresOfficialSeal;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string CategoryAr { get; private set; } = string.Empty;
    public string BodyTemplate { get; private set; } = string.Empty;
    public string? FooterText { get; private set; }
    public string? DefaultHeaderLinesJson { get; private set; }
    public string? DefaultFooterText { get; private set; }
    public bool ShowBarcodeByDefault { get; private set; } = true;
    public bool RequiresOfficialSeal { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(
        string nameAr,
        string categoryAr,
        string bodyTemplate,
        string? footerText,
        string? defaultHeaderLinesJson,
        string? defaultFooterText,
        bool showBarcodeByDefault,
        bool requiresOfficialSeal,
        bool isActive,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        if (string.IsNullOrWhiteSpace(nameAr))
            throw new DomainRuleException("TPL_NAME_REQUIRED", "اسم قالب الخطاب مطلوب.");
        if (string.IsNullOrWhiteSpace(bodyTemplate))
            throw new DomainRuleException("TPL_BODY_REQUIRED", "نص قالب الخطاب مطلوب.");

        NameAr = nameAr.Trim();
        CategoryAr = string.IsNullOrWhiteSpace(categoryAr) ? "عام" : categoryAr.Trim();
        BodyTemplate = bodyTemplate;
        FooterText = string.IsNullOrWhiteSpace(footerText) ? null : footerText.Trim();
        DefaultHeaderLinesJson = string.IsNullOrWhiteSpace(defaultHeaderLinesJson) ? null : defaultHeaderLinesJson.Trim();
        DefaultFooterText = string.IsNullOrWhiteSpace(defaultFooterText) ? FooterText : defaultFooterText.Trim();
        ShowBarcodeByDefault = showBarcodeByDefault;
        RequiresOfficialSeal = requiresOfficialSeal;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }
}

public static class OfficialBrandingDefaults
{
    public const string CountryHeaderLine1 = "منظومة الإدارة الإلكترونية";
    public const string MinistryHeaderLineAr = "";
    public const string AuthorityNameAr = "نظام تراسل للمراسلات الإدارية";
    public const string AuthorityShortNameAr = "تراسل";
    public const string SubUnitHeaderAr = "";
    public const string CountryHeaderEn = "Electronic Administration System";
    public const string MinistryHeaderEn = "";
    public const string AuthorityNameEn = "Tarasol Correspondence Management System";
    public const string LeftHeaderTemplateAr = "الرقم المرجعي: {{RegistryNumber}}\nالتاريخ الهجري: {{HijriDate}}\nالموافق: {{GregorianDate}}";
    public const string FooterAddressLineAr = "وثيقة رسمية صادرة إلكترونياً عبر نظام «تراسل»";
    public const string FooterContactLineAr = "";
    public const string WatermarkPatternTemplate = "{{AuthorityShortName}} | {{Username}} | {{ServerUtc}} | {{RegistryNumber}}";
    public const string PrimaryColorHex = "#0F4C4C";
    public const string DeepColorHex = "#0D3A34";
    public const string AccentGoldHex = "#C9A65B";
    public const int LogoHeightMm = 29;
    public const double WatermarkLogoOpacity = 0.05d;
    public const bool ShowWatermarkLogo = true;
}

public class AuthorityBranding : AuditableEntity
{
    private static readonly System.Text.RegularExpressions.Regex HexColorRegex =
        new("^#[0-9A-Fa-f]{6}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    protected AuthorityBranding() { }

    public AuthorityBranding(
        string countryHeaderLine1,
        string authorityNameAr,
        string authorityShortNameAr,
        string subUnitHeaderAr,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Code = "DEFAULT";
        ApplyDetails(
            countryHeaderLine1,
            OfficialBrandingDefaults.MinistryHeaderLineAr,
            authorityNameAr,
            authorityShortNameAr,
            subUnitHeaderAr,
            OfficialBrandingDefaults.CountryHeaderEn,
            OfficialBrandingDefaults.MinistryHeaderEn,
            OfficialBrandingDefaults.AuthorityNameEn,
            OfficialBrandingDefaults.LeftHeaderTemplateAr,
            OfficialBrandingDefaults.FooterAddressLineAr,
            OfficialBrandingDefaults.FooterContactLineAr,
            OfficialBrandingDefaults.WatermarkPatternTemplate,
            OfficialBrandingDefaults.PrimaryColorHex,
            OfficialBrandingDefaults.DeepColorHex,
            OfficialBrandingDefaults.AccentGoldHex,
            OfficialBrandingDefaults.LogoHeightMm,
            OfficialBrandingDefaults.WatermarkLogoOpacity,
            OfficialBrandingDefaults.ShowWatermarkLogo,
            true,
            true);
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = "DEFAULT";
    public string CountryHeaderLine1 { get; private set; } = OfficialBrandingDefaults.CountryHeaderLine1;
    public string MinistryHeaderLineAr { get; private set; } = OfficialBrandingDefaults.MinistryHeaderLineAr;
    public string AuthorityNameAr { get; private set; } = OfficialBrandingDefaults.AuthorityNameAr;
    public string AuthorityShortNameAr { get; private set; } = OfficialBrandingDefaults.AuthorityShortNameAr;
    public string SubUnitHeaderAr { get; private set; } = OfficialBrandingDefaults.SubUnitHeaderAr;
    public string CountryHeaderEn { get; private set; } = OfficialBrandingDefaults.CountryHeaderEn;
    public string MinistryHeaderEn { get; private set; } = OfficialBrandingDefaults.MinistryHeaderEn;
    public string AuthorityNameEn { get; private set; } = OfficialBrandingDefaults.AuthorityNameEn;
    public string LeftHeaderTemplateAr { get; private set; } = OfficialBrandingDefaults.LeftHeaderTemplateAr;
    public string FooterAddressLineAr { get; private set; } = OfficialBrandingDefaults.FooterAddressLineAr;
    public string FooterContactLineAr { get; private set; } = OfficialBrandingDefaults.FooterContactLineAr;
    public string WatermarkPatternTemplate { get; private set; } = OfficialBrandingDefaults.WatermarkPatternTemplate;
    public string PrimaryColorHex { get; private set; } = OfficialBrandingDefaults.PrimaryColorHex;
    public string DeepColorHex { get; private set; } = OfficialBrandingDefaults.DeepColorHex;
    public string AccentGoldHex { get; private set; } = OfficialBrandingDefaults.AccentGoldHex;
    public int LogoHeightMm { get; private set; } = OfficialBrandingDefaults.LogoHeightMm;
    public double WatermarkLogoOpacity { get; private set; } = OfficialBrandingDefaults.WatermarkLogoOpacity;
    public bool ShowWatermarkLogo { get; private set; } = OfficialBrandingDefaults.ShowWatermarkLogo;
    public bool ShowEmblemInLetterhead { get; private set; } = true;
    public bool ShowDividerLine { get; private set; } = true;
    public string? LogoStoragePath { get; private set; }
    public string? LogoMimeType { get; private set; }
    public string? LogoETag { get; private set; }

    public void UpdateDetails(
        string countryHeaderLine1,
        string? ministryHeaderLineAr,
        string authorityNameAr,
        string authorityShortNameAr,
        string subUnitHeaderAr,
        string? countryHeaderEn,
        string? ministryHeaderEn,
        string? authorityNameEn,
        string leftHeaderTemplateAr,
        string footerAddressLineAr,
        string footerContactLineAr,
        string watermarkPatternTemplate,
        string primaryColorHex,
        string deepColorHex,
        string accentGoldHex,
        int? logoHeightMm,
        double? watermarkLogoOpacity,
        bool? showWatermarkLogo,
        bool showEmblemInLetterhead,
        bool showDividerLine,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        ApplyDetails(
            countryHeaderLine1,
            ministryHeaderLineAr,
            authorityNameAr,
            authorityShortNameAr,
            subUnitHeaderAr,
            countryHeaderEn,
            ministryHeaderEn,
            authorityNameEn,
            leftHeaderTemplateAr,
            footerAddressLineAr,
            footerContactLineAr,
            watermarkPatternTemplate,
            primaryColorHex,
            deepColorHex,
            accentGoldHex,
            logoHeightMm ?? OfficialBrandingDefaults.LogoHeightMm,
            watermarkLogoOpacity ?? OfficialBrandingDefaults.WatermarkLogoOpacity,
            showWatermarkLogo ?? OfficialBrandingDefaults.ShowWatermarkLogo,
            showEmblemInLetterhead,
            showDividerLine);
        MarkUpdated(utcNow, actorUserId);
    }

    public void ResetToDefaults(DateTime utcNow, Guid? actorUserId = null)
    {
        ApplyDetails(
            OfficialBrandingDefaults.CountryHeaderLine1,
            OfficialBrandingDefaults.MinistryHeaderLineAr,
            OfficialBrandingDefaults.AuthorityNameAr,
            OfficialBrandingDefaults.AuthorityShortNameAr,
            OfficialBrandingDefaults.SubUnitHeaderAr,
            OfficialBrandingDefaults.CountryHeaderEn,
            OfficialBrandingDefaults.MinistryHeaderEn,
            OfficialBrandingDefaults.AuthorityNameEn,
            OfficialBrandingDefaults.LeftHeaderTemplateAr,
            OfficialBrandingDefaults.FooterAddressLineAr,
            OfficialBrandingDefaults.FooterContactLineAr,
            OfficialBrandingDefaults.WatermarkPatternTemplate,
            OfficialBrandingDefaults.PrimaryColorHex,
            OfficialBrandingDefaults.DeepColorHex,
            OfficialBrandingDefaults.AccentGoldHex,
            OfficialBrandingDefaults.LogoHeightMm,
            OfficialBrandingDefaults.WatermarkLogoOpacity,
            OfficialBrandingDefaults.ShowWatermarkLogo,
            true,
            true);
        LogoStoragePath = null;
        LogoMimeType = null;
        LogoETag = "default-official-logo";
        MarkUpdated(utcNow, actorUserId);
    }

    public void SetCustomLogo(string storagePath, string mimeType, string eTag, DateTime utcNow, Guid? actorUserId = null)
    {
        LogoStoragePath = storagePath;
        LogoMimeType = mimeType;
        LogoETag = eTag;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ClearCustomLogo(DateTime utcNow, Guid? actorUserId = null)
    {
        LogoStoragePath = null;
        LogoMimeType = null;
        LogoETag = "default-official-logo";
        MarkUpdated(utcNow, actorUserId);
    }

    private void ApplyDetails(
        string countryHeaderLine1,
        string? ministryHeaderLineAr,
        string authorityNameAr,
        string authorityShortNameAr,
        string subUnitHeaderAr,
        string? countryHeaderEn,
        string? ministryHeaderEn,
        string? authorityNameEn,
        string leftHeaderTemplateAr,
        string footerAddressLineAr,
        string footerContactLineAr,
        string watermarkPatternTemplate,
        string primaryColorHex,
        string deepColorHex,
        string accentGoldHex,
        int logoHeightMm,
        double watermarkLogoOpacity,
        bool showWatermarkLogo,
        bool showEmblemInLetterhead,
        bool showDividerLine)
    {
        if (string.IsNullOrWhiteSpace(authorityNameAr))
            throw new DomainRuleException("BRANDING_NAME_REQUIRED", "الاسم الرسمي للجهة مطلوب.");

        CountryHeaderLine1 = string.IsNullOrWhiteSpace(countryHeaderLine1) ? OfficialBrandingDefaults.CountryHeaderLine1 : countryHeaderLine1.Trim();
        MinistryHeaderLineAr = ministryHeaderLineAr?.Trim() ?? OfficialBrandingDefaults.MinistryHeaderLineAr;
        AuthorityNameAr = authorityNameAr.Trim();
        AuthorityShortNameAr = string.IsNullOrWhiteSpace(authorityShortNameAr) ? AuthorityNameAr : authorityShortNameAr.Trim();
        SubUnitHeaderAr = subUnitHeaderAr?.Trim() ?? string.Empty;
        CountryHeaderEn = countryHeaderEn?.Trim() ?? OfficialBrandingDefaults.CountryHeaderEn;
        MinistryHeaderEn = ministryHeaderEn?.Trim() ?? OfficialBrandingDefaults.MinistryHeaderEn;
        AuthorityNameEn = authorityNameEn?.Trim() ?? OfficialBrandingDefaults.AuthorityNameEn;
        LeftHeaderTemplateAr = string.IsNullOrWhiteSpace(leftHeaderTemplateAr)
            ? OfficialBrandingDefaults.LeftHeaderTemplateAr
            : leftHeaderTemplateAr.Trim();
        FooterAddressLineAr = footerAddressLineAr?.Trim() ?? string.Empty;
        FooterContactLineAr = footerContactLineAr?.Trim() ?? string.Empty;
        WatermarkPatternTemplate = string.IsNullOrWhiteSpace(watermarkPatternTemplate)
            ? OfficialBrandingDefaults.WatermarkPatternTemplate
            : watermarkPatternTemplate.Trim();
        PrimaryColorHex = ValidateHex(primaryColorHex, OfficialBrandingDefaults.PrimaryColorHex);
        DeepColorHex = ValidateHex(deepColorHex, OfficialBrandingDefaults.DeepColorHex);
        AccentGoldHex = ValidateHex(accentGoldHex, OfficialBrandingDefaults.AccentGoldHex);
        LogoHeightMm = Math.Clamp(logoHeightMm, 20, 45);
        WatermarkLogoOpacity = Math.Clamp(watermarkLogoOpacity, 0d, 0.20d);
        ShowWatermarkLogo = showWatermarkLogo;
        ShowEmblemInLetterhead = showEmblemInLetterhead;
        ShowDividerLine = showDividerLine;
    }

    private static string ValidateHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var trimmed = hex.Trim();
        if (!HexColorRegex.IsMatch(trimmed))
            throw new DomainRuleException("BRANDING_COLOR_INVALID", $"قيمة اللون غير صالحة ({trimmed}). استخدم صيغة #RRGGBB.");
        return trimmed.ToUpperInvariant();
    }
}

public class OfficialStamp : AuditableEntity
{
    protected OfficialStamp() { }

    public OfficialStamp(
        string code,
        string nameAr,
        Guid? departmentId,
        string imageStoragePath,
        string sha256Hash,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        DepartmentId = departmentId;
        ImageStoragePath = imageStoragePath;
        Sha256Hash = sha256Hash.ToUpperInvariant();
        IsActive = true;
        MarkCreated(utcNow, actorUserId);
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public Guid? DepartmentId { get; private set; }
    public string ImageStoragePath { get; private set; } = string.Empty;
    public string Sha256Hash { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public void UpdateDetails(string nameAr, Guid? departmentId, bool isActive, DateTime utcNow, Guid? actorUserId = null)
    {
        NameAr = nameAr.Trim();
        DepartmentId = departmentId;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ReplaceImage(string imageStoragePath, string sha256Hash, DateTime utcNow, Guid? actorUserId = null)
    {
        ImageStoragePath = imageStoragePath;
        Sha256Hash = sha256Hash.ToUpperInvariant();
        MarkUpdated(utcNow, actorUserId);
    }
}

/// <summary>
/// Configurable referral rule controlling who can refer correspondences to whom and by which mode.
/// Default behavior when no rule matches the source is ALLOWED for everyone.
/// </summary>
public class RoutingRule : AuditableEntity
{
    protected RoutingRule() { }

    public RoutingRule(
        Guid? fromDepartmentId,
        string? fromRoleCode,
        Guid? toDepartmentId,
        string? toRoleCode,
        bool allowExclusive,
        bool allowSharedNeedsReply,
        bool allowSharedForInfo,
        bool allowInternalAssignment,
        bool isAllowed,
        string? notesAr,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        Update(fromDepartmentId, fromRoleCode, toDepartmentId, toRoleCode,
            allowExclusive, allowSharedNeedsReply, allowSharedForInfo, allowInternalAssignment,
            isAllowed, isActive: true, notesAr, utcNow, actorUserId);
        MarkCreated(utcNow, actorUserId);
    }

    public Guid? FromDepartmentId { get; private set; }
    public string? FromRoleCode { get; private set; }
    public Guid? ToDepartmentId { get; private set; }
    public string? ToRoleCode { get; private set; }
    public bool AllowExclusive { get; private set; } = true;
    public bool AllowSharedNeedsReply { get; private set; } = true;
    public bool AllowSharedForInfo { get; private set; } = true;
    public bool AllowInternalAssignment { get; private set; } = true;
    public bool IsAllowed { get; private set; } = true;
    public bool IsActive { get; private set; } = true;
    public string? NotesAr { get; private set; }

    public void Update(
        Guid? fromDepartmentId,
        string? fromRoleCode,
        Guid? toDepartmentId,
        string? toRoleCode,
        bool allowExclusive,
        bool allowSharedNeedsReply,
        bool allowSharedForInfo,
        bool allowInternalAssignment,
        bool isAllowed,
        bool isActive,
        string? notesAr,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        FromDepartmentId = fromDepartmentId;
        FromRoleCode = string.IsNullOrWhiteSpace(fromRoleCode) ? null : fromRoleCode.Trim();
        ToDepartmentId = toDepartmentId;
        ToRoleCode = string.IsNullOrWhiteSpace(toRoleCode) ? null : toRoleCode.Trim();
        AllowExclusive = allowExclusive;
        AllowSharedNeedsReply = allowSharedNeedsReply;
        AllowSharedForInfo = allowSharedForInfo;
        AllowInternalAssignment = allowInternalAssignment;
        IsAllowed = isAllowed;
        IsActive = isActive;
        NotesAr = string.IsNullOrWhiteSpace(notesAr) ? null : notesAr.Trim();
        MarkUpdated(utcNow, actorUserId);
    }
}

/// <summary>
/// Configurable tracking rule defining who can inspect the full Arabic correspondence timeline ("سير المعاملة")
/// and who can assign tasks internally to employees inside their department.
/// </summary>
public class TrackingRule : AuditableEntity
{
    protected TrackingRule() { }

    public TrackingRule(
        Guid? departmentId,
        string? roleCode,
        Guid? userId,
        bool canViewAllTimelines,
        bool canAssignInternally,
        string? notesAr,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        Update(departmentId, roleCode, userId, canViewAllTimelines, canAssignInternally, isActive: true, notesAr, utcNow, actorUserId);
        MarkCreated(utcNow, actorUserId);
    }

    public Guid? DepartmentId { get; private set; }
    public string? RoleCode { get; private set; }
    public Guid? UserId { get; private set; }
    public bool CanViewAllTimelines { get; private set; } = true;
    public bool CanAssignInternally { get; private set; } = true;
    public bool IsActive { get; private set; } = true;
    public string? NotesAr { get; private set; }

    public void Update(
        Guid? departmentId,
        string? roleCode,
        Guid? userId,
        bool canViewAllTimelines,
        bool canAssignInternally,
        bool isActive,
        string? notesAr,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        if (!departmentId.HasValue && string.IsNullOrWhiteSpace(roleCode) && !userId.HasValue)
        {
            throw new DomainRuleException("BR-TRACK-TARGET", "يجب تحديد إدارة أو دور أو مستخدم للقاعدة.");
        }
        DepartmentId = departmentId;
        RoleCode = string.IsNullOrWhiteSpace(roleCode) ? null : roleCode.Trim();
        UserId = userId;
        CanViewAllTimelines = canViewAllTimelines;
        CanAssignInternally = canAssignInternally;
        IsActive = isActive;
        NotesAr = string.IsNullOrWhiteSpace(notesAr) ? null : notesAr.Trim();
        MarkUpdated(utcNow, actorUserId);
    }
}
