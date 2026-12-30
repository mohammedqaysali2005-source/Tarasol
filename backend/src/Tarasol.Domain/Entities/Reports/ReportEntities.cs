using Tarasol.Domain.Common;
using Tarasol.Domain.Enums;

namespace Tarasol.Domain.Entities.Reports;

public class ReportDefinition : AuditableEntity
{
    protected ReportDefinition() { }

    public ReportDefinition(
        string reportCode,
        string groupNameAr,
        string titleAr,
        string descriptionAr,
        string requiredPermissionCode,
        bool supportsPdf,
        bool supportsExcel,
        bool supportsWord,
        bool requiresAdminApp,
        int displayOrder,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        ReportCode = reportCode.Trim().ToUpperInvariant();
        GroupNameAr = groupNameAr.Trim();
        TitleAr = titleAr.Trim();
        DescriptionAr = descriptionAr.Trim();
        RequiredPermissionCode = requiredPermissionCode.Trim();
        SupportsPdf = supportsPdf;
        SupportsExcel = supportsExcel;
        SupportsWord = supportsWord;
        RequiresAdminApp = requiresAdminApp;
        DisplayOrder = displayOrder;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string ReportCode { get; private set; } = string.Empty;
    public string GroupNameAr { get; private set; } = string.Empty;
    public string TitleAr { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
    public string RequiredPermissionCode { get; private set; } = string.Empty;
    public bool SupportsPdf { get; private set; }
    public bool SupportsExcel { get; private set; }
    public bool SupportsWord { get; private set; }
    public bool RequiresAdminApp { get; private set; }
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string PageOrientation { get; private set; } = "Auto";
    public bool UseAuthorityLetterhead { get; private set; } = true;
    public string? CustomSubtitleAr { get; private set; }
    public string? ColumnsConfigJson { get; private set; }
    public string? SignOffBlocksJson { get; private set; }
    public string? AllowedRoleCodesJson { get; private set; }

    public void UpdateCustomization(
        string? titleAr,
        string? descriptionAr,
        string pageOrientation,
        bool useAuthorityLetterhead,
        string? customSubtitleAr,
        string? columnsConfigJson,
        string? signOffBlocksJson,
        string? allowedRoleCodesJson,
        bool isActive,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        var orientation = string.IsNullOrWhiteSpace(pageOrientation) ? "Auto" : pageOrientation.Trim();
        if (orientation is not ("Auto" or "Portrait" or "Landscape"))
        {
            throw new Tarasol.Domain.Exceptions.DomainRuleException("RPT_ORIENTATION_INVALID", "اتجاه الصفحة يجب أن يكون Auto أو Portrait أو Landscape.");
        }

        if (!string.IsNullOrWhiteSpace(titleAr))
        {
            TitleAr = titleAr.Trim();
        }
        if (!string.IsNullOrWhiteSpace(descriptionAr))
        {
            DescriptionAr = descriptionAr.Trim();
        }

        PageOrientation = orientation;
        UseAuthorityLetterhead = useAuthorityLetterhead;
        CustomSubtitleAr = string.IsNullOrWhiteSpace(customSubtitleAr) ? null : customSubtitleAr.Trim();
        ColumnsConfigJson = string.IsNullOrWhiteSpace(columnsConfigJson) ? null : columnsConfigJson.Trim();
        SignOffBlocksJson = string.IsNullOrWhiteSpace(signOffBlocksJson) ? null : signOffBlocksJson.Trim();
        AllowedRoleCodesJson = string.IsNullOrWhiteSpace(allowedRoleCodesJson) ? null : allowedRoleCodesJson.Trim();
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ResetToDefaults(string defaultTitleAr, string defaultDescriptionAr, DateTime utcNow, Guid? actorUserId = null)
    {
        TitleAr = defaultTitleAr.Trim();
        DescriptionAr = defaultDescriptionAr.Trim();
        PageOrientation = "Auto";
        UseAuthorityLetterhead = true;
        CustomSubtitleAr = null;
        ColumnsConfigJson = null;
        SignOffBlocksJson = null;
        AllowedRoleCodesJson = null;
        IsActive = true;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class DocumentPrintLog : AppendOnlyEntity
{
    protected DocumentPrintLog() { }

    public DocumentPrintLog(
        DateTime printedAtUtc,
        Guid userId,
        string username,
        string reportCode,
        Guid? correspondenceId,
        PrintType printType,
        string outputFormat,
        string watermarkText,
        string signatureHmac,
        int copyCount,
        string machineName)
    {
        PrintedAtUtc = printedAtUtc;
        UserId = userId;
        Username = username;
        ReportCode = reportCode;
        CorrespondenceId = correspondenceId;
        PrintType = printType;
        OutputFormat = outputFormat;
        WatermarkText = watermarkText;
        SignatureHmac = signatureHmac;
        CopyCount = copyCount;
        MachineName = machineName;
    }

    public DateTime PrintedAtUtc { get; private set; }
    public Guid UserId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string ReportCode { get; private set; } = string.Empty;
    public Guid? CorrespondenceId { get; private set; }
    public PrintType PrintType { get; private set; }
    public string OutputFormat { get; private set; } = string.Empty;
    public string WatermarkText { get; private set; } = string.Empty;
    public string SignatureHmac { get; private set; } = string.Empty;
    public int CopyCount { get; private set; }
    public string MachineName { get; private set; } = string.Empty;
}
