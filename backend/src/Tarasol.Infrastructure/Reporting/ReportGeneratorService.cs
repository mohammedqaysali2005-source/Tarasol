using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.CustomProperties;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.VariantTypes;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;
using OxDocument = DocumentFormat.OpenXml.Wordprocessing.Document;
using OxColor = DocumentFormat.OpenXml.Wordprocessing.Color;

namespace Tarasol.Infrastructure.Reporting;

public sealed class ReportGeneratorService : IReportGenerator
{
    private readonly TarasolDbContext _db;
    private readonly DapperReportDataService _dataService;
    private readonly IBarcodeGenerator _barcode;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;
    private readonly IHijriClockService _hijriClock;
    private readonly IAuthorityBrandingService? _brandingService;
    private readonly IForensicWatermarkService? _forensicWatermark;
    private readonly byte[] _hmacSecret;

    public ReportGeneratorService(
        TarasolDbContext db,
        DapperReportDataService dataService,
        IBarcodeGenerator barcode,
        ICurrentUserService currentUser,
        IServerClock clock,
        IHijriClockService hijriClock,
        IConfiguration configuration,
        Microsoft.Extensions.Hosting.IHostEnvironment environment,
        IAuthorityBrandingService? brandingService = null,
        IForensicWatermarkService? forensicWatermark = null)
    {
        _db = db;
        _dataService = dataService;
        _barcode = barcode;
        _currentUser = currentUser;
        _clock = clock;
        _hijriClock = hijriClock;
        _brandingService = brandingService;
        _forensicWatermark = forensicWatermark;

        var secret = configuration["Security:QrHmacSecret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            if (Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsDevelopment(environment)
                || Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsEnvironment(environment, "IntegrationTesting"))
            {
                secret = configuration["Jwt:SigningKey"] ?? "Tarasol_Report_Watermark_Secret_2026_YE!";
            }
            else
            {
                throw new InvalidOperationException("Security:QrHmacSecret must be configured in non-development environments.");
            }
        }

        _hmacSecret = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    }

    public async Task<GeneratedReportResult> GenerateAsync(
        string reportCode,
        ReportOutputFormat format,
        ReportFilterRequest filters,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = reportCode.Trim().ToUpperInvariant();
        var def = await _db.ReportDefinitions
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReportCode == normalizedCode && r.IsActive, cancellationToken)
            ?? throw new NotFoundException(nameof(ReportDefinition), normalizedCode);

        if (def.RequiresAdminApp && (!_currentUser.IsAdminApp || !string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ForbiddenAccessException("BR-RPT28-ADMIN", "تقرير الحوكمة وأمن المعلومات (RPT-28) حصري لمسؤولي تقنية المعلومات فقط.");
        }

        if (!string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase)
            && !ReportCatalogDefaults.IsRoleAllowed(def.AllowedRoleCodesJson, _currentUser.RoleCode))
        {
            throw new ForbiddenAccessException("BR-RPT-ROLE", $"لا يملك دورك الحالي صلاحية الوصول إلى التقرير {normalizedCode}.");
        }

        var formatSupported = format switch
        {
            ReportOutputFormat.Pdf => def.SupportsPdf,
            ReportOutputFormat.Excel => def.SupportsExcel,
            ReportOutputFormat.Docx => def.SupportsWord,
            ReportOutputFormat.ThermalZpl => normalizedCode is "RPT-22" or "RPT-23" or "RPT-25",
            _ => false
        };
        if (!formatSupported)
        {
            throw new Domain.Exceptions.DomainRuleException("BR-RPT-FORMAT", $"صيغة التصدير ({format}) غير مفعّلة لهذا التقرير ({normalizedCode}).");
        }

        var (activeYear, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var username = _currentUser.Username ?? "system";
        var userId = _currentUser.UserId ?? Guid.Empty;

        var forensicTraceCode = _currentUser.ForensicTraceCode;
        string? fullNameAr = null;
        if (userId != Guid.Empty)
        {
            var userMeta = await _db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.ForensicTraceCode, FullName = u.Employee.FullNameAr })
                .FirstOrDefaultAsync(cancellationToken);
            if (userMeta is not null)
            {
                if (string.IsNullOrWhiteSpace(forensicTraceCode)) forensicTraceCode = userMeta.ForensicTraceCode;
                fullNameAr = userMeta.FullName;
            }
        }
        if (string.IsNullOrWhiteSpace(forensicTraceCode)) forensicTraceCode = "TR-SYS0-0";

        var branding = _brandingService is not null
            ? await _brandingService.GetBrandingAsync(cancellationToken)
            : CreateDefaultBrandingDto();
        var logo = _brandingService is not null
            ? await _brandingService.GetLogoAsync(cancellationToken)
            : new BrandingLogoResult(QuestPdfResourceRegistry.EmblemBytes, "image/png", "default", false);

        var signatureHex = Convert.ToHexString(HMACSHA256.HashData(
            _hmacSecret,
            Encoding.UTF8.GetBytes($"{normalizedCode}|{username}|{forensicTraceCode}|{utcNow.ToUnixTimeSeconds()}")))[..16];
        var printEventCode = $"PRT-{utcNow:yyyyMMdd}-{signatureHex[..4]}";

        var dlpPolicy = _forensicWatermark is not null
            ? await _forensicWatermark.GetPolicyAsync(cancellationToken)
            : new DlpWatermarkPolicyDto("TraceCodeOnly", 0.14d, "4x6", 4, 6);

        var stampText = _forensicWatermark is not null
            ? _forensicWatermark.FormatUserStampText(forensicTraceCode, fullNameAr, hijriNow, printEventCode, dlpPolicy)
            : $"REF:{forensicTraceCode} · {hijriNow} · {printEventCode}";

        var watermarkText = $"REF:{forensicTraceCode} | TRACE:{printEventCode} | {branding.AuthorityShortNameAr} — {username} | {hijriNow} | {utcNow:yyyy-MM-dd HH:mm} UTC | HMAC:{signatureHex}";
        var footerTraceLine = $"REF:{forensicTraceCode} | TRACE:{printEventCode} | HMAC:{signatureHex}";

        var rawDataset = await _dataService.FetchDatasetAsync(normalizedCode, def.TitleAr, def.GroupNameAr, filters, cancellationToken);
        var (dataset, widthWeights, signOffs) = ApplyCustomizations(rawDataset, def);

        var isCleanOfficialDelivery = normalizedCode == "RPT-24" && filters.CleanOfficialDelivery;
        var isMinimalFooter = string.Equals(dlpPolicy.WatermarkMode, "MinimalFooterForExternalOfficial", StringComparison.OrdinalIgnoreCase);
        byte[]? tiledGridPng = null;
        if (!isCleanOfficialDelivery && !isMinimalFooter)
        {
            var isLandscape = string.Equals(def.PageOrientation, "Landscape", StringComparison.OrdinalIgnoreCase)
                || (!string.Equals(def.PageOrientation, "Portrait", StringComparison.OrdinalIgnoreCase) && (dataset.Headers.Count > 7 || normalizedCode is "RPT-26" or "RPT-28"));
            tiledGridPng = _forensicWatermark?.RenderWatermarkGridTilePng(
                stampText,
                dlpPolicy,
                isLandscape ? 842 : 595,
                isLandscape ? 595 : 842);
        }

        GeneratedReportResult output;
        PrintType printType;

        switch (format)
        {
            case ReportOutputFormat.ThermalZpl:
                output = await RenderZplResultAsync(normalizedCode, dataset, filters, branding, utcNow, hijriNow, activeYear, cancellationToken);
                printType = PrintType.BarcodeLabel;
                break;

            case ReportOutputFormat.Excel:
                output = new GeneratedReportResult(
                    RenderExcel(dataset, branding, logo, signOffs, watermarkText, footerTraceLine, forensicTraceCode, username, printEventCode, signatureHex, hijriNow, utcNow),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"{normalizedCode}_{utcNow:yyyyMMdd_HHmmss}.xlsx");
                printType = PrintType.ReportExcel;
                break;

            case ReportOutputFormat.Docx:
                output = new GeneratedReportResult(
                    RenderDocx(dataset, def, branding, logo, signOffs, watermarkText, footerTraceLine, stampText, forensicTraceCode, printEventCode, signatureHex, hijriNow, utcNow, isCleanOfficialDelivery),
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    $"{normalizedCode}_{utcNow:yyyyMMdd_HHmmss}.docx");
                printType = normalizedCode == "RPT-24" ? PrintType.OfficialLetter : PrintType.ReportWord;
                break;

            case ReportOutputFormat.Pdf:
            default:
                output = new GeneratedReportResult(
                    RenderPdf(dataset, def, widthWeights, signOffs, branding, logo, watermarkText, footerTraceLine, forensicTraceCode, printEventCode, signatureHex, tiledGridPng, hijriNow, utcNow, isCleanOfficialDelivery, isMinimalFooter),
                    "application/pdf",
                    $"{normalizedCode}_{utcNow:yyyyMMdd_HHmmss}.pdf");
                printType = normalizedCode switch
                {
                    "RPT-22" => PrintType.CoverSheet,
                    "RPT-23" => PrintType.BarcodeLabel,
                    "RPT-24" => PrintType.OfficialLetter,
                    "RPT-25" => PrintType.ExternalReceipt,
                    _ => PrintType.ReportPdf
                };
                break;
        }

        _db.DocumentPrintLogs.Add(new DocumentPrintLog(
            utcNow.UtcDateTime,
            userId,
            username,
            normalizedCode,
            filters.CorrespondenceId ?? dataset.CoverDetail?.Id,
            printType,
            format.ToString().ToUpperInvariant(),
            watermarkText,
            signatureHex,
            1,
            Environment.MachineName));

        await _db.SaveChangesAsync(cancellationToken);
        return output;
    }

    private async Task<GeneratedReportResult> RenderZplResultAsync(
        string code,
        ReportTabularDataset dataset,
        ReportFilterRequest filters,
        AuthorityBrandingDto branding,
        DateTimeOffset utcNow,
        string hijriNow,
        short activeYear,
        CancellationToken cancellationToken)
    {
        var cover = dataset.CoverDetail;
        var regNum = cover?.RegistryNumber ?? $"IN-{activeYear}-00000";
        var qrPayload = !string.IsNullOrWhiteSpace(cover?.SignedQrPayload)
            ? cover.SignedQrPayload
            : _barcode.GenerateSignedQrPayload(regNum, cover?.HijriYear ?? activeYear, utcNow);

        var requestedSize = string.IsNullOrWhiteSpace(filters.LabelSize) ? "LBL-50X25" : filters.LabelSize.Trim().ToUpperInvariant();
        var labelTpl = await _db.BarcodeLabelTemplates.AsNoTracking()
            .FirstOrDefaultAsync(t => t.IsActive && t.Code == requestedSize, cancellationToken)
            ?? await _db.BarcodeLabelTemplates.AsNoTracking()
                .FirstOrDefaultAsync(t => t.IsActive && t.IsDefault, cancellationToken);

        var zpl = _barcode.RenderZplLabel(new ZplLabelRequest(
            requestedSize,
            regNum,
            cover?.Subject ?? dataset.TitleAr,
            cover?.RegisteredHijriDate ?? hijriNow,
            utcNow.ToString("yyyy-MM-dd"),
            qrPayload,
            cover?.DepartmentNameAr ?? branding.AuthorityNameAr,
            labelTpl?.ZplTemplate,
            branding.AuthorityShortNameAr));

        return new GeneratedReportResult(
            Encoding.UTF8.GetBytes(zpl),
            "text/plain; charset=utf-8",
            $"{code}_{regNum}.zpl");
    }

    private byte[] RenderPdf(
        ReportTabularDataset data,
        ReportDefinition def,
        IReadOnlyList<float> widthWeights,
        IReadOnlyList<ReportSignOffBlockDto> signOffs,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        string watermarkText,
        string footerTraceLine,
        string forensicTraceCode,
        string printEventCode,
        string signatureHex,
        byte[]? tiledGridPng,
        string hijriNow,
        DateTimeOffset utcNow,
        bool cleanOfficialDelivery,
        bool isMinimalFooter = false)
    {
        QuestPdfResourceRegistry.EnsureInitialized();

        if (data.ReportCode == "RPT-24" && data.LetterDetail is not null)
        {
            return RenderOfficialLetterPdf(
                data.LetterDetail, branding, logo, watermarkText, footerTraceLine,
                forensicTraceCode, printEventCode, signatureHex, tiledGridPng, utcNow, cleanOfficialDelivery, isMinimalFooter);
        }

        if (data.ReportCode == "RPT-22" && data.CoverDetail is not null)
        {
            return RenderReceiptVoucherA5Pdf(
                data.CoverDetail, branding, logo, tiledGridPng, watermarkText, footerTraceLine,
                forensicTraceCode, printEventCode, signatureHex, utcNow, isMinimalFooter);
        }

        var primary = branding.PrimaryColorHex;
        var deep = branding.DeepColorHex;

        var useLandscape = string.Equals(def.PageOrientation, "Landscape", StringComparison.OrdinalIgnoreCase)
            || (!string.Equals(def.PageOrientation, "Portrait", StringComparison.OrdinalIgnoreCase) && (data.Headers.Count > 7 || data.ReportCode is "RPT-26" or "RPT-28"));

        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: string.IsNullOrWhiteSpace(data.SubtitleAr) ? $"{data.ReportCode}: {data.TitleAr}" : $"{data.ReportCode}: {data.TitleAr} — {data.SubtitleAr}",
            GroupNameAr: data.GroupNameAr,
            ReferenceNumber: data.CoverDetail?.RegistryNumber ?? data.ReportCode,
            HijriDateText: data.CoverDetail?.RegisteredHijriDate ?? hijriNow,
            GregorianDateText: $"{utcNow:yyyy-MM-dd}",
            AttachmentsCount: data.CoverDetail?.AttachmentCount,
            CompactA5: false,
            ShowFullLetterhead: def.UseAuthorityLetterhead);

        var pdfDoc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(useLandscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(22);
                page.ContentFromRightToLeft();
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily("Alexandria").FontSize(9).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, tiledGridPng, watermarkText, cleanOfficialDelivery, isMinimalFooter);

                page.Header().PaddingBottom(8).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(8);

                    if (data.SummaryMetrics.Count > 0)
                    {
                        col.Item().Background("#FBF9F5").Border(1).BorderColor("#E5DEC9").Padding(8).Row(mRow =>
                        {
                            foreach (var kv in data.SummaryMetrics)
                            {
                                mRow.RelativeItem().Column(mc =>
                                {
                                    mc.Item().Text(kv.Key).FontSize(8).FontColor("#6B7280");
                                    mc.Item().Text(kv.Value).Bold().FontSize(10.5f).FontColor(primary);
                                });
                            }
                        });
                    }

                    if (data.CoverDetail is not null && data.ReportCode is "RPT-22" or "RPT-23" or "RPT-25")
                    {
                        RenderCoverOrLetterPdfSection(col, data, branding, utcNow);
                    }
                    else if (data.Headers.Count > 0)
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                for (var i = 0; i < data.Headers.Count; i++)
                                {
                                    var w = i < widthWeights.Count && widthWeights[i] > 0.2f ? widthWeights[i] : 1f;
                                    cols.RelativeColumn(w);
                                }
                            });

                            table.Header(header =>
                            {
                                foreach (var h in data.Headers)
                                {
                                    header.Cell().Background(primary).Padding(5)
                                        .Text(h).Bold().FontSize(8.5f).FontColor(Colors.White);
                                }
                            });

                            var rowIndex = 0;
                            foreach (var row in data.Rows)
                            {
                                var bg = rowIndex++ % 2 == 0 ? "#FFFFFF" : "#FBF9F5";
                                foreach (var cell in row)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Background(bg).Padding(4)
                                        .Text(cell).FontSize(8);
                                }
                            }
                        });
                    }

                    if (signOffs.Count > 0)
                    {
                        col.Item().PaddingTop(14).Row(sRow =>
                        {
                            sRow.Spacing(12);
                            foreach (var block in signOffs.Take(3))
                            {
                                sRow.RelativeItem().BorderTop(1).BorderColor("#CBD5E1").PaddingTop(6).Column(sc =>
                                {
                                    sc.Item().Text(block.TitleAr).Bold().FontSize(9).FontColor(deep);
                                    if (!string.IsNullOrWhiteSpace(block.SubtitleAr))
                                    {
                                        sc.Item().Text(block.SubtitleAr).FontSize(8).FontColor("#6B7280");
                                    }
                                    sc.Item().PaddingTop(14).Text("التوقيع: ............................").FontSize(8).FontColor("#94A3B8");
                                });
                            }
                        });
                    }
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(
                        f,
                        branding,
                        null,
                        watermarkText,
                        includePageNumbers: true));
            });
        });

        pdfDoc.WithMetadata(new DocumentMetadata
        {
            Title = $"{data.ReportCode} - {data.TitleAr}",
            Author = forensicTraceCode,
            Creator = "Tarasol DLP Report Studio",
            Keywords = $"TraceCode={forensicTraceCode}; Event={printEventCode}; Hmac={signatureHex}"
        });

        return pdfDoc.GeneratePdf();
    }

    private byte[] RenderOfficialLetterPdf(
        OfficialLetterDetail letter,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        string watermarkText,
        string footerTraceLine,
        string forensicTraceCode,
        string printEventCode,
        string signatureHex,
        byte[]? tiledGridPng,
        DateTimeOffset utcNow,
        bool cleanOfficialDelivery,
        bool isMinimalFooter = false)
    {
        var primary = branding.PrimaryColorHex;
        var deep = branding.DeepColorHex;
        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: null,
            GroupNameAr: letter.DepartmentNameAr,
            ReferenceNumber: letter.RegistryNumber,
            HijriDateText: letter.HijriDateText,
            GregorianDateText: letter.GregorianDateText,
            AttachmentsCount: letter.AttachmentCount,
            CustomRightHeader: letter.CustomRightHeader,
            CustomLeftHeader: letter.CustomLeftHeader,
            CompactA5: false,
            ShowFullLetterhead: true);

        var pdfDoc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(34);
                page.MarginVertical(28);
                page.ContentFromRightToLeft();
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily("Amiri").FontSize(12.5f).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, tiledGridPng, watermarkText, cleanOfficialDelivery, isMinimalFooter);

                page.Header().PaddingBottom(10).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(10);

                    if (!string.IsNullOrWhiteSpace(letter.RecipientTitleAr))
                    {
                        col.Item().Text(letter.RecipientTitleAr).FontFamily("Amiri").FontSize(14).Bold().FontColor("#111827");
                    }

                    if (!string.IsNullOrWhiteSpace(letter.LetterSubjectAr))
                    {
                        col.Item().PaddingBottom(4).Text($"الموضوع: {letter.LetterSubjectAr}")
                            .FontFamily("Amiri").FontSize(13.5f).Bold().FontColor(primary);
                    }

                    var paragraphs = letter.LetterBody.Replace("\r\n", "\n").Split('\n');
                    foreach (var p in paragraphs)
                    {
                        if (string.IsNullOrWhiteSpace(p))
                        {
                            col.Item().Height(6);
                        }
                        else
                        {
                            col.Item().Text(p).FontFamily("Amiri").FontSize(12.5f).LineHeight(1.6f);
                        }
                    }

                    col.Item().PaddingTop(22).Row(sigRow =>
                    {
                        if (letter.ShowQrAndBarcode)
                        {
                            var qrPayload = !string.IsNullOrWhiteSpace(letter.SignedQrPayload)
                                ? letter.SignedQrPayload
                                : _barcode.GenerateSignedQrPayload(letter.RegistryNumber, (short)Domain.ValueObjects.OfficialHijriDate.FromServerUtc(utcNow, 0).Year, utcNow);
                            var qrPng = _barcode.GenerateQrPng(qrPayload, 5);
                            var code128Png = _barcode.GenerateCode128Png(letter.RegistryNumber, 220, 48);

                            sigRow.RelativeItem().Column(vc =>
                            {
                                vc.Item().Height(64).Image(qrPng).FitArea();
                                vc.Item().PaddingTop(4).Height(26).Image(code128Png).FitArea();
                            });
                        }
                        else
                        {
                            sigRow.RelativeItem();
                        }

                        sigRow.RelativeItem().AlignLeft().Column(sc =>
                        {
                            if (!string.IsNullOrWhiteSpace(letter.SignatureFooterAr))
                            {
                                foreach (var line in letter.SignatureFooterAr.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                                {
                                    sc.Item().AlignCenter().Text(line).FontFamily("Amiri").FontSize(12.5f).Bold().FontColor(deep);
                                }
                            }
                            if (letter.RequiresOfficialSeal)
                            {
                                sc.Item().PaddingTop(8).AlignCenter().Text("(الختم الرسمي)").FontFamily("Alexandria").FontSize(8).FontColor("#6B7280");
                            }
                        });
                    });
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(
                        f,
                        branding,
                        letter.CustomFooterText,
                        cleanOfficialDelivery ? footerTraceLine : watermarkText,
                        includePageNumbers: true));
            });
        });

        pdfDoc.WithMetadata(new DocumentMetadata
        {
            Title = $"RPT-24 - {letter.LetterSubjectAr}",
            Author = forensicTraceCode,
            Creator = "Tarasol DLP Letter Studio",
            Keywords = $"TraceCode={forensicTraceCode}; Event={printEventCode}; Hmac={signatureHex}; CleanOfficial={cleanOfficialDelivery}"
        });

        return pdfDoc.GeneratePdf();
    }

    private static void RenderPdfLogo(IContainer container, BrandingLogoResult logo)
    {
        if (string.Equals(logo.ContentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase))
        {
            var svg = Encoding.UTF8.GetString(logo.Content);
            container.Svg(svg);
        }
        else
        {
            container.Image(logo.Content).FitArea();
        }
    }

    private byte[] RenderReceiptVoucherA5Pdf(
        CorrespondenceCoverDetail cover,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        byte[]? tiledGridPng,
        string watermarkText,
        string footerTraceLine,
        string forensicTraceCode,
        string printEventCode,
        string signatureHex,
        DateTimeOffset utcNow,
        bool isMinimalFooter)
    {
        var primary = branding.PrimaryColorHex;
        var deep = branding.DeepColorHex;
        var qrPayload = !string.IsNullOrWhiteSpace(cover.SignedQrPayload)
            ? cover.SignedQrPayload
            : _barcode.GenerateSignedQrPayload(cover.RegistryNumber, cover.HijriYear, utcNow);
        var qrPng = _barcode.GenerateQrPng(qrPayload, 6);
        var code128Png = _barcode.GenerateCode128Png(cover.RegistryNumber, 240, 48);
        var regDateGreg = cover.RegisteredAtUtc.AddHours(3).ToString("yyyy/MM/dd HH:mm");

        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: "سند استلام وقيد معاملة (A5)",
            GroupNameAr: cover.DepartmentNameAr,
            ReferenceNumber: cover.RegistryNumber,
            HijriDateText: cover.RegisteredHijriDate,
            GregorianDateText: regDateGreg,
            AttachmentsCount: cover.AttachmentCount,
            CompactA5: true,
            ShowFullLetterhead: true);

        var pdfDoc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A5);
                page.Margin(18);
                page.ContentFromRightToLeft();
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily("Alexandria").FontSize(9f).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, tiledGridPng, watermarkText, cleanOfficialDelivery: false, isMinimalFooter);

                page.Header().PaddingBottom(6).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Background("#FBF9F5").Border(1).BorderColor("#E5DEC9").Padding(8).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text("رقم القيد").FontSize(7.5f).FontColor("#64748B");
                            c.Item().Text(cover.RegistryNumber).Bold().FontSize(11.5f).FontColor(primary);
                            c.Item().PaddingTop(4).Height(26).Image(code128Png).FitArea();
                        });
                        r.ConstantItem(64).Height(64).AlignLeft().Image(qrPng).FitArea();
                    });

                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(cols => { cols.ConstantColumn(105); cols.RelativeColumn(); });
                        void AddRow(string label, string value)
                        {
                            t.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").PaddingVertical(4.5f).Text(label).Bold().FontColor(deep);
                            t.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").PaddingVertical(4.5f).Text(value);
                        }
                        AddRow("نوع المعاملة", cover.DirectionAr);
                        AddRow("الجهة المرسلة / المستلمة", string.IsNullOrWhiteSpace(cover.ExternalEntityNameAr) ? cover.DepartmentNameAr : cover.ExternalEntityNameAr);
                        AddRow("الإدارة المختصة", cover.DepartmentNameAr);
                        AddRow("الموضوع", cover.Subject);
                        AddRow("عدد المرفقات", cover.AttachmentCount.ToString());
                    });

                    col.Item().PaddingTop(14).Border(1).BorderColor("#CBD5E1").Padding(10).Row(s =>
                    {
                        s.RelativeItem().Column(c =>
                        {
                            c.Item().Text("اسم المستلم").Bold().FontSize(8.5f).FontColor(deep);
                            c.Item().PaddingTop(14).Text("....................................").FontColor("#94A3B8");
                        });
                        s.RelativeItem().Column(c =>
                        {
                            c.Item().Text("التوقيع والتاريخ").Bold().FontSize(8.5f).FontColor(deep);
                            c.Item().PaddingTop(14).Text("....................................").FontColor("#94A3B8");
                        });
                    });
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(
                        f, branding, null, footerTraceLine, includePageNumbers: true));
            });
        });

        pdfDoc.WithMetadata(new DocumentMetadata
        {
            Title = $"سند قيد - {cover.RegistryNumber}",
            Author = forensicTraceCode,
            Creator = "Tarasol A5 Receipt Voucher",
            Keywords = $"TraceCode={forensicTraceCode}; Event={printEventCode}; Hmac={signatureHex}"
        });
        return pdfDoc.GeneratePdf();
    }

    private void RenderCoverOrLetterPdfSection(ColumnDescriptor col, ReportTabularDataset data, AuthorityBrandingDto branding, DateTimeOffset utcNow)
    {
        var cover = data.CoverDetail!;
        var primary = branding.PrimaryColorHex;
        var qrPayload = !string.IsNullOrWhiteSpace(cover.SignedQrPayload)
            ? cover.SignedQrPayload
            : _barcode.GenerateSignedQrPayload(cover.RegistryNumber, cover.HijriYear, utcNow);
        var code128Png = _barcode.GenerateCode128Png(cover.RegistryNumber, 300, 72);
        var qrPng = _barcode.GenerateQrPng(qrPayload, 6);

        col.Item().Border(1.5f).BorderColor(primary).Padding(12).Column(box =>
        {
            box.Spacing(8);
            box.Item().Row(top =>
            {
                top.RelativeItem().Column(info =>
                {
                    info.Item().Text($"رقم القيد: {cover.RegistryNumber}").Bold().FontSize(13).FontColor(primary);
                    info.Item().Text($"النوع: {cover.DirectionAr} — {cover.ClassificationAr}").FontSize(10);
                    info.Item().Text($"الموضوع: {cover.Subject}").Bold().FontSize(11).FontFamily("Amiri");
                    info.Item().Text($"الإدارة المالكة: {cover.DepartmentNameAr}").FontSize(9.5f);
                    if (!string.IsNullOrWhiteSpace(cover.ExternalEntityNameAr))
                    {
                        info.Item().Text($"الجهة: {cover.ExternalEntityNameAr}").FontSize(9.5f);
                    }
                    info.Item().Text($"الأولوية: {cover.PriorityAr} | السرية: {cover.SecrecyAr} | الحالة: {cover.StatusAr}").FontSize(9);
                });

                top.ConstantItem(96).AlignLeft().Height(96).Image(qrPng).FitArea();
            });

            if (!string.IsNullOrWhiteSpace(cover.SummaryAr))
            {
                box.Item().Background("#FBF9F5").Padding(10).Text(cover.SummaryAr).FontFamily("Amiri").FontSize(11);
            }

            box.Item().AlignCenter().Height(52).Image(code128Png).FitArea();
        });
    }

    private static byte[] RenderExcel(
        ReportTabularDataset data,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        IReadOnlyList<ReportSignOffBlockDto> signOffs,
        string watermarkText,
        string footerTraceLine,
        string forensicTraceCode,
        string username,
        string printEventCode,
        string signatureHex,
        string hijriNow,
        DateTimeOffset utcNow)
    {
        using var wb = new XLWorkbook();
        wb.Properties.Author = forensicTraceCode;
        wb.Properties.Keywords = $"TraceCode={forensicTraceCode}; Event={printEventCode}; Hmac={signatureHex}";
        wb.Properties.Comments = watermarkText;

        var ws = wb.Worksheets.Add(data.ReportCode);
        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: data.SubtitleAr,
            GroupNameAr: data.GroupNameAr,
            ReferenceNumber: data.CoverDetail?.RegistryNumber ?? data.ReportCode,
            HijriDateText: hijriNow,
            GregorianDateText: utcNow.ToString("yyyy-MM-dd"),
            AttachmentsCount: data.CoverDetail?.AttachmentCount);

        var headerRow = OfficialDocumentTemplateBuilder.ApplyExcelLetterheadAndFooter(
            ws, data.Headers.Count, branding, logo, headerCtx, $"{data.ReportCode}: {data.TitleAr}", data.SubtitleAr, footerTraceLine);

        for (var c = 0; c < data.Headers.Count; c++)
        {
            var cell = ws.Cell(headerRow, c + 1);
            cell.Value = data.Headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(branding.PrimaryColorHex);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        for (var r = 0; r < data.Rows.Count; r++)
        {
            var rowValues = data.Rows[r];
            for (var c = 0; c < rowValues.Count; c++)
            {
                var cell = ws.Cell(headerRow + 1 + r, c + 1);
                cell.Value = rowValues[c];
                if (r % 2 == 1)
                {
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FBF9F5");
                }
            }
        }

        if (signOffs.Count > 0)
        {
            var signRow = headerRow + data.Rows.Count + 3;
            for (var i = 0; i < Math.Min(3, signOffs.Count); i++)
            {
                var colIdx = (i * 2) + 1;
                ws.Cell(signRow, colIdx).Value = signOffs[i].TitleAr;
                ws.Cell(signRow, colIdx).Style.Font.Bold = true;
                ws.Cell(signRow + 1, colIdx).Value = signOffs[i].SubtitleAr ?? "التوقيع: ................";
            }
        }

        ws.Columns().AdjustToContents(12, 48);

        var dlpWs = wb.Worksheets.Add("_TRSL_DLP");
        dlpWs.Visibility = XLWorksheetVisibility.VeryHidden;
        dlpWs.Cell(1, 1).Value = "ForensicTraceCode";
        dlpWs.Cell(1, 2).Value = forensicTraceCode;
        dlpWs.Cell(2, 1).Value = "Username";
        dlpWs.Cell(2, 2).Value = username;
        dlpWs.Cell(3, 1).Value = "TraceEventCode";
        dlpWs.Cell(3, 2).Value = printEventCode;
        dlpWs.Cell(4, 1).Value = "GeneratedAtUtc";
        dlpWs.Cell(4, 2).Value = utcNow.ToString("O");
        dlpWs.Cell(5, 1).Value = "SignatureHmac";
        dlpWs.Cell(5, 2).Value = signatureHex;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static byte[] RenderDocx(
        ReportTabularDataset data,
        ReportDefinition def,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        IReadOnlyList<ReportSignOffBlockDto> signOffs,
        string watermarkText,
        string footerTraceLine,
        string stampText,
        string forensicTraceCode,
        string printEventCode,
        string signatureHex,
        string hijriNow,
        DateTimeOffset utcNow,
        bool cleanOfficialDelivery)
    {
        var primaryHex = branding.PrimaryColorHex.TrimStart('#');
        var deepHex = branding.DeepColorHex.TrimStart('#');

        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            doc.PackageProperties.Creator = forensicTraceCode;
            doc.PackageProperties.LastModifiedBy = forensicTraceCode;
            doc.PackageProperties.Keywords = $"TraceCode={forensicTraceCode}; Event={printEventCode}; Hmac={signatureHex}";

            var customPropsPart = doc.AddCustomFilePropertiesPart();
            customPropsPart.Properties = new Properties(
                CreateCustomDocxProp(2, "TarasolTraceCode", forensicTraceCode),
                CreateCustomDocxProp(3, "TarasolTraceEvent", printEventCode),
                CreateCustomDocxProp(4, "TarasolSignatureHmac", signatureHex));

            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new OxDocument();
            var body = mainPart.Document.AppendChild(new Body());

            string? customFooterText = null;
            if (data.ReportCode == "RPT-24" && data.LetterDetail is not null)
            {
                var l = data.LetterDetail;
                customFooterText = l.CustomFooterText;
                var ctx = new OfficialHeaderContext(
                    GroupNameAr: l.DepartmentNameAr,
                    ReferenceNumber: l.RegistryNumber,
                    HijriDateText: l.HijriDateText,
                    GregorianDateText: l.GregorianDateText,
                    AttachmentsCount: l.AttachmentCount,
                    CustomRightHeader: l.CustomRightHeader,
                    CustomLeftHeader: l.CustomLeftHeader,
                    ShowFullLetterhead: true);
                OfficialDocumentTemplateBuilder.AppendDocxLetterhead(body, mainPart, branding, logo, ctx);

                if (!string.IsNullOrWhiteSpace(l.RecipientTitleAr))
                {
                    body.AppendChild(CreateRtlParagraph(l.RecipientTitleAr, true, "26", "111827", JustificationValues.Right, lineSpacing: "360"));
                }
                if (!string.IsNullOrWhiteSpace(l.LetterSubjectAr))
                {
                    body.AppendChild(CreateRtlParagraph($"الموضوع: {l.LetterSubjectAr}", true, "26", primaryHex, JustificationValues.Right, lineSpacing: "360"));
                }
                foreach (var p in l.LetterBody.Replace("\r\n", "\n").Split('\n'))
                {
                    body.AppendChild(CreateRtlParagraph(p, false, "24", "17202A", JustificationValues.Both, lineSpacing: "384"));
                }
                if (!string.IsNullOrWhiteSpace(l.SignatureFooterAr))
                {
                    body.AppendChild(CreateRtlParagraph(l.SignatureFooterAr, true, "24", deepHex, JustificationValues.Left, lineSpacing: "360"));
                }
            }
            else
            {
                var ctx = new OfficialHeaderContext(
                    GroupNameAr: data.GroupNameAr,
                    ReferenceNumber: data.CoverDetail?.RegistryNumber ?? data.ReportCode,
                    HijriDateText: data.CoverDetail?.RegisteredHijriDate ?? hijriNow,
                    GregorianDateText: utcNow.ToString("yyyy-MM-dd"),
                    AttachmentsCount: data.CoverDetail?.AttachmentCount,
                    ShowFullLetterhead: def.UseAuthorityLetterhead);
                OfficialDocumentTemplateBuilder.AppendDocxLetterhead(body, mainPart, branding, logo, ctx);

                body.AppendChild(CreateRtlParagraph($"{data.ReportCode}: {data.TitleAr}", true, "24", primaryHex));
                if (!string.IsNullOrWhiteSpace(data.SubtitleAr))
                {
                    body.AppendChild(CreateRtlParagraph(data.SubtitleAr, false, "20", "4B5563"));
                }

                if (data.CoverDetail is not null)
                {
                    var c = data.CoverDetail;
                    body.AppendChild(CreateRtlParagraph($"رقم القيد: {c.RegistryNumber} — {c.DirectionAr}", true, "22", primaryHex));
                    body.AppendChild(CreateRtlParagraph($"الموضوع: {c.Subject}", true, "22", "17202A"));
                    if (!string.IsNullOrWhiteSpace(c.SummaryAr))
                    {
                        body.AppendChild(CreateRtlParagraph(c.SummaryAr, false, "22", "17202A"));
                    }
                }
                else
                {
                    if (data.Headers.Count > 0 || data.Rows.Count > 0)
                    {
                        const int maxDocxRows = 2000;
                        var tbl = new DocumentFormat.OpenXml.Wordprocessing.Table(
                            new TableProperties(
                                new TableBorders(
                                    new TopBorder { Val = BorderValues.Single, Size = 4, Color = primaryHex },
                                    new BottomBorder { Val = BorderValues.Single, Size = 4, Color = primaryHex },
                                    new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "D1D5DB" },
                                    new RightBorder { Val = BorderValues.Single, Size = 4, Color = "D1D5DB" },
                                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "E5E7EB" },
                                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "E5E7EB" }),
                                new BiDiVisual()));

                        if (data.Headers.Count > 0)
                        {
                            var hdrRow = new DocumentFormat.OpenXml.Wordprocessing.TableRow();
                            foreach (var h in data.Headers)
                            {
                                hdrRow.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.TableCell(
                                    new TableCellProperties(new Shading { Val = ShadingPatternValues.Clear, Fill = primaryHex }),
                                    CreateRtlParagraph(h, true, "18", "FFFFFF", JustificationValues.Center)));
                            }
                            tbl.AppendChild(hdrRow);
                        }

                        foreach (var row in data.Rows.Take(maxDocxRows))
                        {
                            var tr = new DocumentFormat.OpenXml.Wordprocessing.TableRow();
                            foreach (var cell in row)
                            {
                                tr.AppendChild(new DocumentFormat.OpenXml.Wordprocessing.TableCell(
                                    CreateRtlParagraph(cell, false, "18", "17202A", JustificationValues.Right)));
                            }
                            tbl.AppendChild(tr);
                        }
                        body.AppendChild(tbl);

                        if (data.Rows.Count > maxDocxRows)
                        {
                            body.AppendChild(CreateRtlParagraph(
                                $"تنبيه: تم عرض أول {maxDocxRows} صف من أصل {data.Rows.Count} صف في صيغة Word. للحصول على جميع الصفوف استخدم التصدير إلى Excel.",
                                true, "18", "B45309", JustificationValues.Right));
                        }
                    }
                }

                if (signOffs.Count > 0)
                {
                    var signLine = string.Join("   —   ", signOffs.Take(3).Select(s => $"{s.TitleAr} ({s.SubtitleAr ?? "التوقيع"})"));
                    body.AppendChild(CreateRtlParagraph(signLine, true, "20", deepHex));
                }
            }

            var headerPart = OfficialDocumentTemplateBuilder.BuildDocxHeaderWithWatermarks(
                mainPart, branding, logo, stampText, cleanOfficialDelivery);
            var footerPart = OfficialDocumentTemplateBuilder.BuildDocxFooter(
                mainPart, branding, customFooterText, cleanOfficialDelivery ? footerTraceLine : watermarkText);

            body.AppendChild(new SectionProperties(
                new HeaderReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(headerPart) },
                new FooterReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(footerPart) }));

            mainPart.Document.Save();
        }

        return ms.ToArray();
    }

    private static CustomDocumentProperty CreateCustomDocxProp(int pid, string name, string value) =>
        new()
        {
            FormatId = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}",
            PropertyId = pid,
            Name = name,
            VTLPWSTR = new VTLPWSTR(value)
        };

    private static (ReportTabularDataset Dataset, IReadOnlyList<float> WidthWeights, IReadOnlyList<ReportSignOffBlockDto> SignOffs) ApplyCustomizations(
        ReportTabularDataset dataset,
        ReportDefinition def)
    {
        var signOffs = new List<ReportSignOffBlockDto>();
        if (!string.IsNullOrWhiteSpace(def.SignOffBlocksJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ReportSignOffBlockDto>>(def.SignOffBlocksJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed is not null) signOffs = parsed;
            }
            catch { /* keep empty on malformed json */ }
        }

        var subtitle = !string.IsNullOrWhiteSpace(def.CustomSubtitleAr) ? def.CustomSubtitleAr! : dataset.SubtitleAr;
        var defaultCols = ReportCatalogDefaults.GetDefaultColumns(dataset.ReportCode);
        var defaultWeights = Enumerable.Range(0, dataset.Headers.Count)
            .Select(i => i < defaultCols.Count ? defaultCols[i].WidthWeight : 1f)
            .ToArray();

        if (string.IsNullOrWhiteSpace(def.ColumnsConfigJson) || dataset.CoverDetail is not null || dataset.LetterDetail is not null)
        {
            return (dataset with { SubtitleAr = subtitle }, defaultWeights, signOffs);
        }

        List<ReportColumnConfigDto>? colsCfg = null;
        try
        {
            colsCfg = JsonSerializer.Deserialize<List<ReportColumnConfigDto>>(def.ColumnsConfigJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch { /* fall back */ }

        if (colsCfg is null || colsCfg.Count == 0 || dataset.Headers.Count == 0)
        {
            return (dataset with { SubtitleAr = subtitle }, defaultWeights, signOffs);
        }

        var orderedVisible = colsCfg
            .OrderBy(c => c.Order)
            .Select(c => new
            {
                Config = c,
                SourceIndex = ResolveSourceColumnIndex(c.Key, dataset.Headers, defaultCols)
            })
            .Where(x => x.Config.Visible && x.SourceIndex >= 0 && x.SourceIndex < dataset.Headers.Count)
            .ToList();

        if (orderedVisible.Count == 0)
        {
            return (dataset with { SubtitleAr = subtitle }, defaultWeights, signOffs);
        }

        var newHeaders = orderedVisible
            .Select(x => string.IsNullOrWhiteSpace(x.Config.LabelAr) ? dataset.Headers[x.SourceIndex] : x.Config.LabelAr.Trim())
            .ToList();
        var newWeights = orderedVisible.Select(x => x.Config.WidthWeight > 0.2f ? x.Config.WidthWeight : 1f).ToArray();
        var newRows = dataset.Rows
            .Select(r => (IReadOnlyList<string>)orderedVisible.Select(x => x.SourceIndex < r.Count ? r[x.SourceIndex] : string.Empty).ToList())
            .ToList();

        return (dataset with { SubtitleAr = subtitle, Headers = newHeaders, Rows = newRows }, newWeights, signOffs);
    }

    private static int ResolveSourceColumnIndex(string key, IReadOnlyList<string> headers, IReadOnlyList<ReportColumnConfigDto> defaults)
    {
        if (key.StartsWith("col_", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(key.AsSpan(4), out var idx))
        {
            return idx;
        }

        for (var i = 0; i < defaults.Count; i++)
        {
            if (string.Equals(defaults[i].Key, key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        for (var i = 0; i < headers.Count; i++)
        {
            if (string.Equals(headers[i], key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private static AuthorityBrandingDto CreateDefaultBrandingDto() => new(
        Domain.Entities.Config.OfficialBrandingDefaults.CountryHeaderLine1,
        Domain.Entities.Config.OfficialBrandingDefaults.AuthorityNameAr,
        Domain.Entities.Config.OfficialBrandingDefaults.AuthorityShortNameAr,
        Domain.Entities.Config.OfficialBrandingDefaults.SubUnitHeaderAr,
        Domain.Entities.Config.OfficialBrandingDefaults.LeftHeaderTemplateAr,
        Domain.Entities.Config.OfficialBrandingDefaults.FooterAddressLineAr,
        Domain.Entities.Config.OfficialBrandingDefaults.FooterContactLineAr,
        Domain.Entities.Config.OfficialBrandingDefaults.WatermarkPatternTemplate,
        Domain.Entities.Config.OfficialBrandingDefaults.PrimaryColorHex,
        Domain.Entities.Config.OfficialBrandingDefaults.DeepColorHex,
        Domain.Entities.Config.OfficialBrandingDefaults.AccentGoldHex,
        true,
        true,
        false,
        "image/png",
        "default-official-logo",
        "/api/directory/branding/logo",
        Domain.Entities.Config.OfficialBrandingDefaults.MinistryHeaderLineAr,
        Domain.Entities.Config.OfficialBrandingDefaults.CountryHeaderEn,
        Domain.Entities.Config.OfficialBrandingDefaults.MinistryHeaderEn,
        Domain.Entities.Config.OfficialBrandingDefaults.AuthorityNameEn,
        Domain.Entities.Config.OfficialBrandingDefaults.LogoHeightMm,
        Domain.Entities.Config.OfficialBrandingDefaults.WatermarkLogoOpacity,
        Domain.Entities.Config.OfficialBrandingDefaults.ShowWatermarkLogo);

    private static Paragraph CreateRtlParagraph(
        string text,
        bool bold,
        string fontSizeHalfPoints,
        string hexColor,
        JustificationValues? align = null,
        string? lineSpacing = null)
    {
        var runProps = new RunProperties(
            new RunFonts { Ascii = "Alexandria", HighAnsi = "Alexandria", ComplexScript = "Amiri" },
            new FontSize { Val = fontSizeHalfPoints },
            new FontSizeComplexScript { Val = fontSizeHalfPoints },
            new OxColor { Val = hexColor.TrimStart('#') },
            new RightToLeftText());
        if (bold)
        {
            runProps.AppendChild(new Bold());
            runProps.AppendChild(new BoldComplexScript());
        }

        var pProps = new ParagraphProperties(new BiDi(), new Justification { Val = align ?? JustificationValues.Right });
        if (!string.IsNullOrWhiteSpace(lineSpacing))
        {
            pProps.AppendChild(new SpacingBetweenLines { Line = lineSpacing, LineRule = LineSpacingRuleValues.Auto, After = "120" });
        }
        return new Paragraph(pProps, new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }
}
