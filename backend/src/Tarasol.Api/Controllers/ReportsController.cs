using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public sealed class ReportsController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IReportGenerator _reportGenerator;
    private readonly IBarcodeGenerator _barcode;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;
    private readonly IAuthorityBrandingService _branding;
    private readonly IEffectivePermissionResolver _permissions;

    public ReportsController(
        TarasolDbContext db,
        IReportGenerator reportGenerator,
        IBarcodeGenerator barcode,
        ICorrespondenceVisibilityFilter visibility,
        ICurrentUserService currentUser,
        IServerClock clock,
        IAuthorityBrandingService branding,
        IEffectivePermissionResolver permissions)
    {
        _db = db;
        _reportGenerator = reportGenerator;
        _barcode = barcode;
        _visibility = visibility;
        _currentUser = currentUser;
        _clock = clock;
        _branding = branding;
        _permissions = permissions;
    }

    public sealed record VerifyQrRequest(string Payload);
    public sealed record VerifyQrResponse(bool IsValid, string? RegistryNumber, short? HijriYear, string MessageAr);
    public sealed record ReportDefinitionDto(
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
        string? AllowedRoleCodesJson);

    [HttpGet("definitions")]
    [AuthorizePermission("Reports.Read")]
    [ProducesResponseType(typeof(IReadOnlyList<ReportDefinitionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReportDefinitionDto>>> ListDefinitions(CancellationToken cancellationToken)
    {
        var isAdmin = _currentUser.IsAdminApp && string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);
        var raw = await _db.ReportDefinitions
            .AsNoTracking()
            .Where(r => r.IsActive && (!r.RequiresAdminApp || isAdmin))
            .OrderBy(r => r.DisplayOrder)
            .ToListAsync(cancellationToken);

        var items = raw
            .Where(r => isAdmin || ReportCatalogDefaults.IsRoleAllowed(r.AllowedRoleCodesJson, _currentUser.RoleCode))
            .Select(r => new ReportDefinitionDto(
                r.Id, r.ReportCode, r.GroupNameAr, r.TitleAr, r.DescriptionAr,
                r.RequiredPermissionCode, r.SupportsPdf, r.SupportsExcel, r.SupportsWord,
                r.RequiresAdminApp, r.DisplayOrder, r.IsActive,
                r.PageOrientation, r.UseAuthorityLetterhead, r.CustomSubtitleAr,
                r.ColumnsConfigJson, r.SignOffBlocksJson, r.AllowedRoleCodesJson))
            .ToList();
        return Ok(items);
    }

    [HttpPost("{reportCode}/generate")]
    [AuthorizePermission("Reports.Export")]
    public async Task<IActionResult> Generate(
        string reportCode,
        [FromQuery] ReportOutputFormat format = ReportOutputFormat.Pdf,
        [FromBody] ReportFilterRequest? filters = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = reportCode.Trim().ToUpperInvariant();
        var defMeta = await _db.ReportDefinitions.AsNoTracking()
            .Where(r => r.ReportCode == normalizedCode && r.IsActive)
            .Select(r => new { r.RequiresAdminApp, r.RequiredPermissionCode })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(ReportDefinition), normalizedCode);

        if (defMeta.RequiresAdminApp)
        {
            if (!_currentUser.IsAdminApp || !string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase))
            {
                throw new ForbiddenAccessException("BR-RPT28-ADMIN", "تقرير الحوكمة وأمن المعلومات (RPT-28) حصري لمسؤولي تقنية المعلومات فقط.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(defMeta.RequiredPermissionCode) &&
                 !string.Equals(defMeta.RequiredPermissionCode, "Reports.Export", StringComparison.OrdinalIgnoreCase))
        {
            var uid = _currentUser.UserId ?? Guid.Empty;
            if (uid == Guid.Empty || !await _permissions.HasPermissionAsync(uid, defMeta.RequiredPermissionCode, cancellationToken))
            {
                throw new ForbiddenAccessException("BR-RPT-PERM", $"لا تملك الصلاحية المطلوبة ({defMeta.RequiredPermissionCode}) لتصدير هذا التقرير.");
            }
        }

        var generated = await _reportGenerator.GenerateAsync(reportCode, format, filters ?? new ReportFilterRequest(), cancellationToken);
        return File(generated.Content, generated.ContentType, generated.FileName);
    }

    [HttpGet("barcodes/correspondences/{correspondenceId:guid}/code128.png")]
    [AuthorizePermission("Reports.Read")]
    public async Task<IActionResult> GetCode128Png(Guid correspondenceId, CancellationToken cancellationToken)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var regNum = await _db.Correspondences.AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => c.RegistryNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);

        return File(_barcode.GenerateCode128Png(regNum), "image/png");
    }

    [HttpGet("barcodes/correspondences/{correspondenceId:guid}/qr.png")]
    [AuthorizePermission("Reports.Read")]
    public async Task<IActionResult> GetQrPng(Guid correspondenceId, CancellationToken cancellationToken)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var corr = await _db.Correspondences.AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new { c.RegistryNumber, c.HijriYear, c.SignedQrPayload })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);

        var payload = !string.IsNullOrWhiteSpace(corr.SignedQrPayload)
            ? corr.SignedQrPayload
            : _barcode.GenerateSignedQrPayload(corr.RegistryNumber, corr.HijriYear, _clock.UtcNow);

        return File(_barcode.GenerateQrPng(payload), "image/png");
    }

    [HttpGet("barcodes/correspondences/{correspondenceId:guid}/label-zpl")]
    [AuthorizePermission("Reports.Export")]
    public async Task<IActionResult> GetZplLabel(
        Guid correspondenceId,
        [FromQuery] string sizeCode = "LBL-50X25",
        [FromQuery] bool recordPrint = false,
        CancellationToken cancellationToken = default)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var corr = await _db.Correspondences.AsNoTracking()
            .Where(c => c.Id == correspondenceId)
            .Select(c => new
            {
                c.RegistryNumber,
                c.HijriYear,
                c.Subject,
                c.RegisteredHijriDate,
                c.RegisteredAtUtc,
                c.SignedQrPayload,
                DeptName = c.OwnerDepartment.NameAr
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Correspondence), correspondenceId);

        var payload = !string.IsNullOrWhiteSpace(corr.SignedQrPayload)
            ? corr.SignedQrPayload
            : _barcode.GenerateSignedQrPayload(corr.RegistryNumber, corr.HijriYear, _clock.UtcNow);

        var normalizedCode = sizeCode.Trim().ToUpperInvariant();
        var labelTpl = await _db.BarcodeLabelTemplates.AsNoTracking()
            .FirstOrDefaultAsync(t => t.IsActive && t.Code == normalizedCode, cancellationToken)
            ?? await _db.BarcodeLabelTemplates.AsNoTracking()
                .FirstOrDefaultAsync(t => t.IsActive && t.IsDefault, cancellationToken);
        var branding = await _branding.GetBrandingAsync(cancellationToken);

        var zpl = _barcode.RenderZplLabel(new ZplLabelRequest(
            sizeCode, corr.RegistryNumber, corr.Subject, corr.RegisteredHijriDate,
            corr.RegisteredAtUtc.ToString("yyyy-MM-dd"), payload, corr.DeptName,
            labelTpl?.ZplTemplate, branding.AuthorityShortNameAr));

        if (recordPrint)
        {
            var hostHeader = Request.Headers["X-Tarasol-Client-Host"].FirstOrDefault();
            var recordedHost = !string.IsNullOrWhiteSpace(hostHeader)
                ? $"client:{new string(hostHeader.Trim().Where(ch => !char.IsControl(ch)).Take(100).ToArray())}"
                : $"server:{Environment.MachineName}";
            _db.DocumentPrintLogs.Add(new DocumentPrintLog(
                _clock.UtcNow.UtcDateTime,
                _currentUser.UserId ?? Guid.Empty,
                _currentUser.Username ?? "system",
                "RPT-23",
                correspondenceId,
                PrintType.BarcodeLabel,
                "ZPL",
                $"ZPL-{sizeCode}",
                "LABEL",
                1,
                recordedHost));
            await _db.SaveChangesAsync(cancellationToken);
        }

        return Content(zpl, "text/plain; charset=utf-8");
    }

    [HttpPost("barcodes/verify-qr")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(VerifyQrResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<VerifyQrResponse>> VerifyQr([FromBody] VerifyQrRequest request, [FromQuery] bool rejectForged = false, CancellationToken cancellationToken = default)
    {
        if (_barcode.VerifySignedQrPayload(request.Payload, out var regNumber, out var hijriYear))
        {
            return Ok(new VerifyQrResponse(true, regNumber, hijriYear, "توقيع رمز التحقق الرقمي QR سليم ومعتمد."));
        }

        _db.AuditLogs.Add(new Domain.Entities.Audit.AuditLog(
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId,
            _currentUser.Username,
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "QrVerificationFailed",
            "QrPayload",
            null,
            null,
            null,
            null,
            "فشل التحقق من توقيع رمز QR (احتمال تزوير أو تلف الرمز)"));
        await _db.SaveChangesAsync(cancellationToken);

        if (rejectForged)
        {
            throw new DomainRuleException("QR_FORGERY_DETECTED", "فشل التحقق من التوقيع الرقمي لرمز QR: الرمز مزوّر أو معدّل.");
        }

        return Ok(new VerifyQrResponse(false, null, null, "فشل التحقق من التوقيع الرقمي لرمز QR: الرمز مزوّر أو غير صالح."));
    }
}
