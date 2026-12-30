using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/config")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminConfigController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly IFiscalSequenceManager _sequenceManager;
    private readonly IAuthorityBrandingService _branding;
    private readonly IForensicWatermarkService _forensicWatermark;
    private readonly IOfficialDocumentPreviewService _preview;

    public AdminConfigController(
        TarasolDbContext db,
        IServerClock clock,
        ICurrentUserService currentUser,
        IFiscalSequenceManager sequenceManager,
        IAuthorityBrandingService branding,
        IForensicWatermarkService forensicWatermark,
        IOfficialDocumentPreviewService preview)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _sequenceManager = sequenceManager;
        _branding = branding;
        _forensicWatermark = forensicWatermark;
        _preview = preview;
    }

    public sealed record CreateLetterTemplateRequest(
        string Code,
        string NameAr,
        string CategoryAr,
        string BodyTemplate,
        string? FooterText,
        string? DefaultHeaderLinesJson,
        string? DefaultFooterText,
        bool ShowBarcodeByDefault = true,
        bool RequiresOfficialSeal = false);

    public sealed record UpdateLetterTemplateRequest(
        string NameAr,
        string CategoryAr,
        string BodyTemplate,
        string? FooterText,
        string? DefaultHeaderLinesJson,
        string? DefaultFooterText,
        bool ShowBarcodeByDefault,
        bool RequiresOfficialSeal,
        bool IsActive);

    public sealed record CreateLabelTemplateRequest(
        string Code,
        string NameAr,
        int WidthMm,
        int HeightMm,
        int Dpi,
        string ZplTemplate,
        bool IsDefault = false);

    public sealed record UpdateLabelTemplateRequest(
        string NameAr,
        int WidthMm,
        int HeightMm,
        int Dpi,
        string ZplTemplate,
        bool IsDefault,
        bool IsActive);

    public sealed record AdminReportConfigDto(
        Guid Id,
        string ReportCode,
        string GroupNameAr,
        string TitleAr,
        string DescriptionAr,
        string RequiredPermissionCode,
        bool SupportsPdf,
        bool SupportsExcel,
        bool SupportsWord,
        bool RequiresAdminApp,
        int DisplayOrder,
        bool IsActive,
        string PageOrientation,
        bool UseAuthorityLetterhead,
        string? CustomSubtitleAr,
        string? ColumnsConfigJson,
        string? SignOffBlocksJson,
        string? AllowedRoleCodesJson,
        IReadOnlyList<ReportColumnConfigDto> DefaultColumns);

    public sealed record UpdateReportCustomizationRequest(
        string? TitleAr,
        string? DescriptionAr,
        string PageOrientation,
        bool UseAuthorityLetterhead,
        string? CustomSubtitleAr,
        string? ColumnsConfigJson,
        string? SignOffBlocksJson,
        string? AllowedRoleCodesJson,
        bool IsActive);

    public sealed record UpdateSettingRequest(string Key, string Value, string? Category = null, string? DescriptionAr = null);
    public sealed record CreateFiscalYearRequest(short HijriYear, string NameAr, DateOnly StartDateGregorian, bool SetAsActive = true);
    public sealed record UpsertHijriRuleRequest(short HijriYear, byte HijriMonth, short OffsetDays, string ReasonAr);
    public sealed record CreateHolidayRequest(string NameAr, DateOnly HolidayDateGregorian, string HijriDateString, short HijriYear, bool IsRecurringYearly, string? Notes);
    public sealed record CreateSlaPolicyRequest(PriorityLevel Priority, CorrespondenceDirection? Direction, int TargetResponseWorkdays, int WarningThresholdPercent, int EscalationToManagerWorkdays, int EscalationToExecutiveWorkdays);
    public sealed record UpdateSlaPolicyRequest(int TargetResponseWorkdays, int WarningThresholdPercent, int EscalationToManagerWorkdays, int EscalationToExecutiveWorkdays, bool IsActive = true);
    public sealed record CreateLookupItemRequest(string Category, string Code, string NameAr, int DisplayOrder = 0);
    public sealed record UpdateLookupItemRequest(string Category, string NameAr, int DisplayOrder, bool IsActive = true);

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
    {
        var items = await _db.SystemSettings.AsNoTracking()
            .OrderBy(s => s.Category).ThenBy(s => s.Key)
            .Select(s => new
            {
                s.Id,
                s.Key,
                s.Category,
                Value = s.IsSensitive ? "[REDACTED]" : s.Value,
                s.DataType,
                s.DescriptionAr,
                s.IsSensitive,
                s.IsEditableByAdmin,
                s.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSetting([FromBody] UpdateSettingRequest req, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(req.Key))
        {
            throw new DomainRuleException("BR-CFG-KEY", "مفتاح الإعداد مطلوب.");
        }

        var key = req.Key.Trim();
        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (setting is null)
        {
            throw new DomainRuleException("BR-CFG-UNKNOWN", $"مفتاح الإعداد ({key}) غير معرّف في النظام.");
        }

        if (!setting.IsEditableByAdmin)
        {
            throw new ForbiddenAccessException("BR-CFG-LOCKED", $"الإعداد ({key}) مقفل على مستوى النظام ولا يمكن تعديله.");
        }

        if (key.StartsWith("Security.", StringComparison.OrdinalIgnoreCase) || key.StartsWith("Dlp.", StringComparison.OrdinalIgnoreCase))
        {
            await MakerCheckerGuard.EnsureDirectChangeOrSingleAdminAsync(_db, _currentUser, _clock, $"تعديل الإعداد الأمني {key}", cancellationToken);
        }

        var normalizedValue = NormalizeAndValidateSettingValue(setting, req.Value ?? string.Empty);
        setting.UpdateValue(normalizedValue, utcNow, actorId);

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static string NormalizeAndValidateSettingValue(SystemSetting setting, string rawValue)
    {
        var trimmed = rawValue.Trim();

        if (string.Equals(setting.Key, "Dlp.WatermarkMode", StringComparison.OrdinalIgnoreCase))
        {
            var allowed = new HashSet<string>(StringComparer.Ordinal) { "TraceCodeOnly", "TraceCodeAndName", "MinimalFooterForExternalOfficial" };
            if (!allowed.Contains(trimmed))
                throw new DomainRuleException("BR-CFG-VALUE", "وضع العلامة المائية غير صالح.");
            return trimmed;
        }

        if (string.Equals(setting.Key, "Dlp.GridTileOpacity", StringComparison.OrdinalIgnoreCase))
        {
            if (!double.TryParse(trimmed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var opacity))
                throw new DomainRuleException("BR-CFG-VALUE", "قيمة شفافية العلامة المائية غير رقمية.");
            return Math.Clamp(opacity, 0.06d, 0.25d).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        if (string.Equals(setting.Key, "Security.LockoutMaxAttempts", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(trimmed, out var v) || v is < 3 or > 20)
                throw new DomainRuleException("BR-CFG-VALUE", "الحد الأقصى لمحاولات الدخول يجب أن يكون بين 3 و20.");
            return v.ToString();
        }

        if (string.Equals(setting.Key, "Security.LockoutMinutes", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(trimmed, out var v) || v is < 1 or > 1440)
                throw new DomainRuleException("BR-CFG-VALUE", "مدة قفل الحساب يجب أن تكون بين 1 و1440 دقيقة.");
            return v.ToString();
        }

        if (string.Equals(setting.Key, "Security.PasswordMinLength", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(trimmed, out var v) || v is < 6 or > 64)
                throw new DomainRuleException("BR-CFG-VALUE", "الحد الأدنى لطول كلمة المرور يجب أن يكون بين 6 و64 خانة.");
            return v.ToString();
        }

        if (string.Equals(setting.Key, "Client.LatestVersion", StringComparison.OrdinalIgnoreCase)
            || string.Equals(setting.Key, "Client.MinSupportedVersion", StringComparison.OrdinalIgnoreCase))
        {
            if (!Version.TryParse(trimmed, out _))
                throw new DomainRuleException("BR-CFG-VALUE", "صيغة رقم الإصدار غير صالحة (مثال: 2.3.0).");
            return trimmed;
        }

        if (string.Equals(setting.Key, "Client.UpdateCheckIntervalMinutes", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(trimmed, out var v) || v is < 5 or > 1440)
                throw new DomainRuleException("BR-CFG-VALUE", "الفاصل الزمني للفحص الدوري يجب أن يكون بين 5 و1440 دقيقة.");
            return v.ToString();
        }

        if (string.Equals(setting.Key, "Client.UpdatesPath", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(trimmed))
                throw new DomainRuleException("BR-CFG-VALUE", "مسار التحديثات مطلوب (مثل /updates أو رابط HTTPS داخلي).");
            var isRelative = trimmed.StartsWith("/", StringComparison.Ordinal) && !trimmed.StartsWith("//", StringComparison.Ordinal);
            var isHttpUri = Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
                && (string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase));
            if (!isRelative && !isHttpUri)
                throw new DomainRuleException("BR-CFG-VALUE", "مسار التحديثات يجب أن يكون مساراً نسبياً يبدأ بـ / أو رابط HTTP/HTTPS صالحاً.");
            return trimmed.TrimEnd('/');
        }

        if (string.Equals(setting.DataType, "int", StringComparison.OrdinalIgnoreCase) && !int.TryParse(trimmed, out _))
            throw new DomainRuleException("BR-CFG-VALUE", $"الإعداد ({setting.Key}) يتطلب قيمة رقمية صحيحة.");

        if (string.Equals(setting.DataType, "bool", StringComparison.OrdinalIgnoreCase) && !bool.TryParse(trimmed, out _))
            throw new DomainRuleException("BR-CFG-VALUE", $"الإعداد ({setting.Key}) يتطلب قيمة منطقية (true / false).");

        return trimmed;
    }

    [HttpGet("fiscal-years")]
    public async Task<IActionResult> GetFiscalYears(CancellationToken cancellationToken)
        => Ok(await _db.FiscalHijriYears.AsNoTracking()
            .OrderByDescending(y => y.HijriYear)
            .Select(y => new
            {
                y.HijriYear,
                y.NameAr,
                y.StartDateGregorian,
                y.EndDateGregorian,
                y.IsActive,
                y.IsClosed,
                y.ClosedAtUtc,
                CorrespondenceCount = _db.Correspondences.Count(c => c.HijriYear == y.HijriYear && !c.IsDeleted)
            })
            .ToListAsync(cancellationToken));

    [HttpPost("fiscal-years")]
    public async Task<IActionResult> CreateFiscalYear([FromBody] CreateFiscalYearRequest req, CancellationToken cancellationToken)
    {
        if (req.HijriYear is < 1400 or > 1600)
        {
            throw new DomainRuleException("BR-REG-YEAR", "السنة الهجرية يجب أن تكون بين 1400 و 1600.");
        }

        if (await _db.FiscalHijriYears.AnyAsync(y => y.HijriYear == req.HijriYear, cancellationToken))
        {
            throw new DomainRuleException("BR-FY-DUP", $"السنة الهجرية {req.HijriYear} هـ مسجلة مسبقاً.");
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        if (req.SetAsActive)
        {
            var currentActive = await _db.FiscalHijriYears.Where(y => y.IsActive).ToListAsync(cancellationToken);
            foreach (var oldFy in currentActive)
            {
                oldFy.Deactivate(utcNow, actorId);
            }
        }

        var fy = new FiscalHijriYear(
            req.HijriYear,
            string.IsNullOrWhiteSpace(req.NameAr) ? $"السنة الهجرية {req.HijriYear} هـ" : req.NameAr.Trim(),
            req.StartDateGregorian,
            null,
            req.SetAsActive,
            false,
            utcNow,
            actorId);

        _db.FiscalHijriYears.Add(fy);
        await _db.SaveChangesAsync(cancellationToken);
        await _sequenceManager.EnsureYearSequencesAsync(req.HijriYear, cancellationToken);

        return CreatedAtAction(nameof(GetFiscalYears), fy);
    }

    [HttpPost("fiscal-years/{hijriYear:int}/activate")]
    public async Task<IActionResult> ActivateFiscalYear(short hijriYear, CancellationToken cancellationToken)
    {
        var fy = await _db.FiscalHijriYears.FirstOrDefaultAsync(y => y.HijriYear == hijriYear, cancellationToken)
            ?? throw new NotFoundException(nameof(FiscalHijriYear), hijriYear);

        if (fy.IsClosed)
        {
            throw new DomainRuleException("BR-FY-CLOSED", "لا يمكن تنشيط سنة هجرية مغلقة إلا بعد اعتماد طلب إعادة فتح رسمي.");
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var others = await _db.FiscalHijriYears.Where(y => y.IsActive && y.HijriYear != hijriYear).ToListAsync(cancellationToken);
        foreach (var o in others) o.Deactivate(utcNow, actorId);

        fy.Activate(utcNow, actorId);
        await _db.SaveChangesAsync(cancellationToken);
        await _sequenceManager.EnsureYearSequencesAsync(hijriYear, cancellationToken);
        return NoContent();
    }

    [HttpPost("fiscal-years/{hijriYear:int}/close")]
    public async Task<IActionResult> CloseFiscalYear(short hijriYear, CancellationToken cancellationToken)
    {
        var fy = await _db.FiscalHijriYears.FirstOrDefaultAsync(y => y.HijriYear == hijriYear, cancellationToken)
            ?? throw new NotFoundException(nameof(FiscalHijriYear), hijriYear);

        fy.Close(DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime), _clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("hijri-rules")]
    public async Task<IActionResult> GetHijriRules([FromQuery] short? hijriYear, CancellationToken cancellationToken)
    {
        var q = _db.HijriAdjustmentRules.AsNoTracking();
        if (hijriYear.HasValue) q = q.Where(r => r.HijriYear == hijriYear.Value);
        return Ok(await q.OrderBy(r => r.HijriYear).ThenBy(r => r.HijriMonth).ToListAsync(cancellationToken));
    }

    [HttpPut("hijri-rules")]
    public async Task<IActionResult> UpsertHijriRule([FromBody] UpsertHijriRuleRequest req, CancellationToken cancellationToken)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var existing = await _db.HijriAdjustmentRules.FirstOrDefaultAsync(r => r.HijriYear == req.HijriYear && r.HijriMonth == req.HijriMonth, cancellationToken);
        if (existing is not null)
        {
            existing.UpdateOffset(req.OffsetDays, req.ReasonAr, utcNow, actorId);
        }
        else
        {
            _db.HijriAdjustmentRules.Add(new HijriAdjustmentRule(req.HijriYear, req.HijriMonth, req.OffsetDays, req.ReasonAr, utcNow, actorId));
        }

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("holidays")]
    public async Task<IActionResult> GetHolidays(CancellationToken cancellationToken)
        => Ok(await _db.OfficialHolidays.AsNoTracking().OrderBy(h => h.HolidayDateGregorian).ToListAsync(cancellationToken));

    [HttpPost("holidays")]
    public async Task<IActionResult> CreateHoliday([FromBody] CreateHolidayRequest req, CancellationToken cancellationToken)
    {
        var item = new OfficialHoliday(req.NameAr, req.HolidayDateGregorian, req.HijriDateString, req.HijriYear, req.IsRecurringYearly, req.Notes, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.OfficialHolidays.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(item);
    }

    [HttpDelete("holidays/{id:guid}")]
    public async Task<IActionResult> DeleteHoliday(Guid id, CancellationToken cancellationToken)
    {
        var item = await _db.OfficialHolidays.FirstOrDefaultAsync(h => h.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(OfficialHoliday), id);
        item.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("sla-policies")]
    public async Task<IActionResult> GetSlaPolicies(CancellationToken cancellationToken)
        => Ok(await _db.SlaPolicies.AsNoTracking().OrderBy(p => p.Priority).ThenBy(p => p.Direction).ToListAsync(cancellationToken));

    [HttpPost("sla-policies")]
    public async Task<IActionResult> CreateSlaPolicy([FromBody] CreateSlaPolicyRequest req, CancellationToken cancellationToken)
    {
        var exists = await _db.SlaPolicies.AnyAsync(p => p.Priority == req.Priority && p.Direction == req.Direction, cancellationToken);
        if (exists)
        {
            throw new DomainRuleException("BR-SLA-DUP", "توجد سياسة SLA مسجلة مسبقاً لنفس الأولوية والاتجاه.");
        }

        var item = new SlaPolicy(
            req.Priority,
            req.Direction,
            req.TargetResponseWorkdays,
            req.WarningThresholdPercent,
            req.EscalationToManagerWorkdays,
            req.EscalationToExecutiveWorkdays,
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId);
        _db.SlaPolicies.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(item);
    }

    [HttpPut("sla-policies/{id:guid}")]
    public async Task<IActionResult> UpdateSlaPolicy(Guid id, [FromBody] UpdateSlaPolicyRequest req, CancellationToken cancellationToken)
    {
        var item = await _db.SlaPolicies.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(SlaPolicy), id);

        item.Update(
            req.TargetResponseWorkdays,
            req.WarningThresholdPercent,
            req.EscalationToManagerWorkdays,
            req.EscalationToExecutiveWorkdays,
            req.IsActive,
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId);

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("lookups")]
    public async Task<IActionResult> GetLookups([FromQuery] string? category, CancellationToken cancellationToken)
    {
        var q = _db.ReferenceLookupItems.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(l => l.Category == category);
        return Ok(await q.OrderBy(l => l.Category).ThenBy(l => l.DisplayOrder).ThenBy(l => l.NameAr).ToListAsync(cancellationToken));
    }

    [HttpPost("lookups")]
    public async Task<IActionResult> CreateLookup([FromBody] CreateLookupItemRequest req, CancellationToken cancellationToken)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.ReferenceLookupItems.AnyAsync(l => l.Category == req.Category.Trim() && l.Code == code, cancellationToken))
        {
            throw new DomainRuleException("BR-LOOKUP-DUP", $"يوجد عنصر مسبق بالرمز ({code}) داخل فئة ({req.Category}).");
        }

        var item = new ReferenceLookupItem(req.Category, code, req.NameAr, req.DisplayOrder, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.ReferenceLookupItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(item);
    }

    [HttpPut("lookups/{id:guid}")]
    public async Task<IActionResult> UpdateLookup(Guid id, [FromBody] UpdateLookupItemRequest req, CancellationToken cancellationToken)
    {
        var item = await _db.ReferenceLookupItems.FirstOrDefaultAsync(l => l.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ReferenceLookupItem), id);

        item.Update(req.Category, req.NameAr, req.DisplayOrder, req.IsActive, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("lookups/{id:guid}")]
    public async Task<IActionResult> DeleteLookup(Guid id, CancellationToken cancellationToken)
    {
        var item = await _db.ReferenceLookupItems.FirstOrDefaultAsync(l => l.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ReferenceLookupItem), id);

        item.SoftDelete(_clock.UtcNow.UtcDateTime, _currentUser.UserId ?? Guid.Empty);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ==================== Branding & Logo Studio ====================

    [HttpGet("branding")]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> GetBranding(CancellationToken cancellationToken)
        => Ok(await _branding.GetBrandingAsync(cancellationToken));

    [HttpPut("branding")]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> UpdateBranding([FromBody] UpdateAuthorityBrandingRequest req, CancellationToken cancellationToken)
        => Ok(await _branding.UpdateBrandingAsync(req, cancellationToken));

    [HttpPost("branding/logo")]
    [RequestSizeLimit(2 * 1024 * 1024 + 65536)]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> UploadBrandingLogo(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new DomainRuleException("LOGO_EMPTY", "يرجى اختيار ملف شعار صالح (.png أو .svg).");
        }

        await using var stream = file.OpenReadStream();
        return Ok(await _branding.UploadLogoAsync(stream, file.FileName, file.ContentType, cancellationToken));
    }

    [HttpDelete("branding/logo")]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> ResetBrandingLogo(CancellationToken cancellationToken)
        => Ok(await _branding.ResetLogoAsync(cancellationToken));

    [HttpPost("branding/reset")]
    [ProducesResponseType(typeof(AuthorityBrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthorityBrandingDto>> ResetBranding(CancellationToken cancellationToken)
        => Ok(await _branding.ResetBrandingAsync(cancellationToken));

    [HttpPost("branding/preview")]
    public async Task<IActionResult> PreviewBranding([FromBody] UpdateAuthorityBrandingRequest? draft, CancellationToken cancellationToken)
    {
        var png = await _preview.RenderBrandingPreviewPngAsync(draft, cancellationToken);
        return File(png, "image/png");
    }

    [HttpPost("letter-templates/preview")]
    public async Task<IActionResult> PreviewLetterTemplate([FromBody] LetterTemplatePreviewRequest draft, CancellationToken cancellationToken)
    {
        var png = await _preview.RenderLetterTemplatePreviewPngAsync(draft, cancellationToken);
        return File(png, "image/png");
    }

    // ==================== Letter Templates CRUD ====================

    [HttpGet("letter-templates")]
    public async Task<IActionResult> ListLetterTemplates(CancellationToken cancellationToken)
        => Ok(await _db.LetterTemplates.AsNoTracking().OrderBy(t => t.Code)
            .Select(t => new DirectoryController.LetterTemplateDetailDto(
                t.Id, t.Code, t.NameAr, t.CategoryAr, t.BodyTemplate, t.FooterText,
                t.DefaultHeaderLinesJson, t.DefaultFooterText, t.ShowBarcodeByDefault, t.RequiresOfficialSeal, t.IsActive))
            .ToListAsync(cancellationToken));

    [HttpPost("letter-templates")]
    public async Task<IActionResult> CreateLetterTemplate([FromBody] CreateLetterTemplateRequest req, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.NameAr) || string.IsNullOrWhiteSpace(req.BodyTemplate))
        {
            throw new DomainRuleException("TPL_REQUIRED_FIELDS", "رمز القالب واسمه ونصه مطلوبة.");
        }

        var normalizedCode = req.Code.Trim().ToUpperInvariant();
        if (await _db.LetterTemplates.AnyAsync(t => t.Code == normalizedCode, cancellationToken))
        {
            throw new DomainRuleException("TPL_CODE_DUPLICATE", "رمز قالب الخطاب مستخدم مسبقاً.");
        }

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var tpl = new LetterTemplate(
            normalizedCode,
            req.NameAr,
            string.IsNullOrWhiteSpace(req.CategoryAr) ? "عام" : req.CategoryAr,
            req.BodyTemplate,
            req.FooterText,
            now,
            actorId,
            req.DefaultHeaderLinesJson,
            req.DefaultFooterText,
            req.ShowBarcodeByDefault,
            req.RequiresOfficialSeal);
        _db.LetterTemplates.Add(tpl);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LetterTemplate.Created", nameof(LetterTemplate), tpl.Id.ToString(), null, null, null, $"إنشاء قالب خطاب: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new DirectoryController.LetterTemplateDetailDto(
            tpl.Id, tpl.Code, tpl.NameAr, tpl.CategoryAr, tpl.BodyTemplate, tpl.FooterText,
            tpl.DefaultHeaderLinesJson, tpl.DefaultFooterText, tpl.ShowBarcodeByDefault, tpl.RequiresOfficialSeal, tpl.IsActive));
    }

    [HttpPut("letter-templates/{id:guid}")]
    public async Task<IActionResult> UpdateLetterTemplate(Guid id, [FromBody] UpdateLetterTemplateRequest req, CancellationToken cancellationToken)
    {
        var tpl = await _db.LetterTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(LetterTemplate), id);

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        tpl.Update(req.NameAr, req.CategoryAr, req.BodyTemplate, req.FooterText, req.DefaultHeaderLinesJson, req.DefaultFooterText, req.ShowBarcodeByDefault, req.RequiresOfficialSeal, req.IsActive, now, actorId);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LetterTemplate.Updated", nameof(LetterTemplate), tpl.Id.ToString(), null, null, null, $"تحديث قالب خطاب: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new DirectoryController.LetterTemplateDetailDto(
            tpl.Id, tpl.Code, tpl.NameAr, tpl.CategoryAr, tpl.BodyTemplate, tpl.FooterText,
            tpl.DefaultHeaderLinesJson, tpl.DefaultFooterText, tpl.ShowBarcodeByDefault, tpl.RequiresOfficialSeal, tpl.IsActive));
    }

    [HttpDelete("letter-templates/{id:guid}")]
    public async Task<IActionResult> DeleteLetterTemplate(Guid id, CancellationToken cancellationToken)
    {
        var tpl = await _db.LetterTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(LetterTemplate), id);

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        tpl.SoftDelete(now, actorId);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LetterTemplate.Deleted", nameof(LetterTemplate), tpl.Id.ToString(), null, null, null, $"حذف قالب خطاب: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ==================== Label Templates (ZPL) CRUD ====================

    [HttpGet("label-templates")]
    public async Task<IActionResult> ListLabelTemplates(CancellationToken cancellationToken)
        => Ok(await _db.BarcodeLabelTemplates.AsNoTracking().OrderBy(t => t.Code)
            .Select(t => new DirectoryController.LabelTemplateDetailDto(
                t.Id, t.Code, t.NameAr, t.WidthMm, t.HeightMm, t.Dpi, t.ZplTemplate, t.IsDefault, t.IsActive))
            .ToListAsync(cancellationToken));

    [HttpPost("label-templates")]
    public async Task<IActionResult> CreateLabelTemplate([FromBody] CreateLabelTemplateRequest req, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.NameAr) || string.IsNullOrWhiteSpace(req.ZplTemplate))
        {
            throw new DomainRuleException("LABEL_REQUIRED_FIELDS", "رمز القالب واسمه ونص ZPL مطلوبة.");
        }

        var normalizedCode = req.Code.Trim().ToUpperInvariant();
        if (await _db.BarcodeLabelTemplates.AnyAsync(t => t.Code == normalizedCode, cancellationToken))
        {
            throw new DomainRuleException("LABEL_CODE_DUPLICATE", "رمز قالب الملصق مستخدم مسبقاً.");
        }

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;

        if (req.IsDefault)
        {
            var prevDefaults = await _db.BarcodeLabelTemplates.Where(t => t.IsDefault).ToListAsync(cancellationToken);
            foreach (var d in prevDefaults)
            {
                d.SetDefault(false, now, actorId);
            }
        }

        var tpl = new BarcodeLabelTemplate(normalizedCode, req.NameAr, req.WidthMm, req.HeightMm, req.Dpi, req.ZplTemplate, req.IsDefault, now, actorId);
        _db.BarcodeLabelTemplates.Add(tpl);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LabelTemplate.Created", nameof(BarcodeLabelTemplate), tpl.Id.ToString(), null, null, null, $"إنشاء قالب ملصق ZPL: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new DirectoryController.LabelTemplateDetailDto(
            tpl.Id, tpl.Code, tpl.NameAr, tpl.WidthMm, tpl.HeightMm, tpl.Dpi, tpl.ZplTemplate, tpl.IsDefault, tpl.IsActive));
    }

    [HttpPut("label-templates/{id:guid}")]
    public async Task<IActionResult> UpdateLabelTemplate(Guid id, [FromBody] UpdateLabelTemplateRequest req, CancellationToken cancellationToken)
    {
        var tpl = await _db.BarcodeLabelTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(BarcodeLabelTemplate), id);

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;

        if (req.IsDefault && !tpl.IsDefault)
        {
            var prevDefaults = await _db.BarcodeLabelTemplates.Where(t => t.IsDefault && t.Id != id).ToListAsync(cancellationToken);
            foreach (var d in prevDefaults)
            {
                d.SetDefault(false, now, actorId);
            }
        }

        tpl.Update(req.NameAr, req.WidthMm, req.HeightMm, req.Dpi, req.ZplTemplate, req.IsDefault, req.IsActive, now, actorId);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LabelTemplate.Updated", nameof(BarcodeLabelTemplate), tpl.Id.ToString(), null, null, null, $"تحديث قالب ملصق ZPL: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new DirectoryController.LabelTemplateDetailDto(
            tpl.Id, tpl.Code, tpl.NameAr, tpl.WidthMm, tpl.HeightMm, tpl.Dpi, tpl.ZplTemplate, tpl.IsDefault, tpl.IsActive));
    }

    [HttpDelete("label-templates/{id:guid}")]
    public async Task<IActionResult> DeleteLabelTemplate(Guid id, CancellationToken cancellationToken)
    {
        var tpl = await _db.BarcodeLabelTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(BarcodeLabelTemplate), id);

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        tpl.SoftDelete(now, actorId);
        _db.AuditLogs.Add(new AuditLog(now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress, "LabelTemplate.Deleted", nameof(BarcodeLabelTemplate), tpl.Id.ToString(), null, null, null, $"حذف قالب ملصق ZPL: {tpl.NameAr} ({tpl.Code})"));
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ==================== 28 Reports Studio Customization ====================

    [HttpGet("reports")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminReportConfigDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminReportConfigDto>>> ListReportDefinitions(CancellationToken cancellationToken)
    {
        var defs = await _db.ReportDefinitions.AsNoTracking()
            .OrderBy(r => r.DisplayOrder)
            .ToListAsync(cancellationToken);

        return Ok(defs.Select(ToAdminReportDto).ToList());
    }

    [HttpPut("reports/{reportCode}")]
    [ProducesResponseType(typeof(AdminReportConfigDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminReportConfigDto>> UpdateReportCustomization(
        string reportCode,
        [FromBody] UpdateReportCustomizationRequest req,
        CancellationToken cancellationToken)
    {
        var code = (reportCode ?? string.Empty).Trim().ToUpperInvariant();
        var def = await _db.ReportDefinitions.FirstOrDefaultAsync(r => r.ReportCode == code, cancellationToken)
            ?? throw new NotFoundException(nameof(ReportDefinition), reportCode ?? string.Empty);

        ValidateOptionalJsonArray<ReportColumnConfigDto>(req.ColumnsConfigJson, "COLUMNS_JSON_INVALID");
        ValidateOptionalJsonArray<ReportSignOffBlockDto>(req.SignOffBlocksJson, "SIGNOFF_JSON_INVALID");
        ValidateOptionalJsonArray<string>(req.AllowedRoleCodesJson, "ROLES_JSON_INVALID");

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        def.UpdateCustomization(
            req.TitleAr,
            req.DescriptionAr,
            req.PageOrientation,
            req.UseAuthorityLetterhead,
            req.CustomSubtitleAr,
            req.ColumnsConfigJson,
            req.SignOffBlocksJson,
            req.AllowedRoleCodesJson,
            req.IsActive,
            now,
            actorId);

        _db.AuditLogs.Add(new AuditLog(
            now,
            _currentUser.UserId,
            _currentUser.Username ?? "admin",
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "ReportDefinition.Customized",
            nameof(ReportDefinition),
            def.ReportCode,
            null,
            null,
            null,
            $"تخصيص التقرير {def.ReportCode} ({def.TitleAr})"));

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(ToAdminReportDto(def));
    }

    [HttpPost("reports/{reportCode}/reset")]
    [ProducesResponseType(typeof(AdminReportConfigDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminReportConfigDto>> ResetReportCustomization(
        string reportCode,
        CancellationToken cancellationToken)
    {
        var code = (reportCode ?? string.Empty).Trim().ToUpperInvariant();
        var def = await _db.ReportDefinitions.FirstOrDefaultAsync(r => r.ReportCode == code, cancellationToken)
            ?? throw new NotFoundException(nameof(ReportDefinition), reportCode ?? string.Empty);

        var defaults = ReportCatalogDefaults.GetDefaultDefinition(code)
            ?? throw new NotFoundException(nameof(ReportDefinition), reportCode ?? string.Empty);

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        def.ResetToDefaults(defaults.TitleAr, defaults.DescriptionAr, now, actorId);

        _db.AuditLogs.Add(new AuditLog(
            now, _currentUser.UserId, _currentUser.Username ?? "admin", _currentUser.SessionId, _currentUser.IpAddress,
            "ReportDefinition.ResetToDefaults", nameof(ReportDefinition), def.ReportCode, null, null, null,
            $"استعادة الإعدادات الافتراضية للتقرير {def.ReportCode}"));
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(ToAdminReportDto(def));
    }

    [HttpPost("reports/{reportCode}/preview")]
    public async Task<IActionResult> PreviewReportCustomization(
        string reportCode,
        [FromBody] ReportPreviewRequest? draft,
        CancellationToken cancellationToken)
    {
        var png = await _preview.RenderReportPreviewPngAsync(reportCode, draft, cancellationToken);
        return File(png, "image/png");
    }

    public sealed record UpdateDlpPolicyRequest(
        string WatermarkMode,
        double GridTileOpacity,
        string WatermarkGridDensity);

    [HttpGet("dlp")]
    [ProducesResponseType(typeof(DlpWatermarkPolicyDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DlpWatermarkPolicyDto>> GetDlpPolicy(CancellationToken cancellationToken)
        => Ok(await _forensicWatermark.GetPolicyAsync(cancellationToken));

    [HttpPut("dlp")]
    [ProducesResponseType(typeof(DlpWatermarkPolicyDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DlpWatermarkPolicyDto>> UpdateDlpPolicy(
        [FromBody] UpdateDlpPolicyRequest req,
        CancellationToken cancellationToken)
    {
        var allowedModes = new HashSet<string>(StringComparer.Ordinal)
        {
            "TraceCodeOnly",
            "TraceCodeAndName",
            "MinimalFooterForExternalOfficial"
        };
        var mode = allowedModes.Contains(req.WatermarkMode?.Trim() ?? string.Empty)
            ? req.WatermarkMode!.Trim()
            : "TraceCodeOnly";

        var opacity = Math.Clamp(req.GridTileOpacity, 0.06d, 0.25d);
        var density = string.IsNullOrWhiteSpace(req.WatermarkGridDensity) ? "4x6" : req.WatermarkGridDensity.Trim();

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;

        await UpsertDlpSettingAsync("Dlp.WatermarkMode", mode, "وضع عرض البصمة الجنائية (TraceCodeOnly / TraceCodeAndName / MinimalFooterForExternalOfficial)", utcNow, actorId, cancellationToken);
        await UpsertDlpSettingAsync("Dlp.GridTileOpacity", opacity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "شفافية شبكة العلامة المائية لمنع التسريب (0.06 إلى 0.25)", utcNow, actorId, cancellationToken);
        await UpsertDlpSettingAsync("Dlp.WatermarkGridDensity", density, "كثافة شبكة العلامة المائية على ورقة A4", utcNow, actorId, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(await _forensicWatermark.GetPolicyAsync(cancellationToken));
    }

    private async Task UpsertDlpSettingAsync(string key, string value, string descriptionAr, DateTime utcNow, Guid actorId, CancellationToken ct)
    {
        var existing = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (existing is null)
        {
            _db.SystemSettings.Add(new SystemSetting(key, "Dlp", value, "string", descriptionAr, false, true, utcNow, actorId));
        }
        else
        {
            existing.UpdateValue(value, utcNow, actorId);
        }
    }

    private static void ValidateOptionalJsonArray<T>(string? json, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var parsed = JsonSerializer.Deserialize<List<T>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (parsed is null) throw new DomainRuleException(errorCode, "تنسيق JSON غير صالح.");
        }
        catch (JsonException)
        {
            throw new DomainRuleException(errorCode, "تنسيق JSON غير صالح.");
        }
    }

    private static AdminReportConfigDto ToAdminReportDto(ReportDefinition r) => new(
        r.Id, r.ReportCode, r.GroupNameAr, r.TitleAr, r.DescriptionAr,
        r.RequiredPermissionCode, r.SupportsPdf, r.SupportsExcel, r.SupportsWord,
        r.RequiresAdminApp, r.DisplayOrder, r.IsActive,
        r.PageOrientation, r.UseAuthorityLetterhead, r.CustomSubtitleAr,
        r.ColumnsConfigJson, r.SignOffBlocksJson, r.AllowedRoleCodesJson,
        ReportCatalogDefaults.GetDefaultColumns(r.ReportCode));
}
