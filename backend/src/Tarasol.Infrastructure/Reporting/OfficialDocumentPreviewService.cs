using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Config;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Reporting;

/// <summary>
/// Renders pixel-accurate server-side PNG page-1 previews directly through QuestPDF + PDFtoImage
/// using the exact same shared OfficialDocumentTemplateBuilder used for real printed PDFs.
/// </summary>
public sealed class OfficialDocumentPreviewService : IOfficialDocumentPreviewService
{
    private readonly TarasolDbContext _db;
    private readonly IAuthorityBrandingService _branding;
    private readonly IHijriClockService _hijriClock;
    private readonly IForensicWatermarkService _watermark;
    private readonly IBarcodeGenerator _barcode;

    public OfficialDocumentPreviewService(
        TarasolDbContext db,
        IAuthorityBrandingService branding,
        IHijriClockService hijriClock,
        IForensicWatermarkService watermark,
        IBarcodeGenerator barcode)
    {
        _db = db;
        _branding = branding;
        _hijriClock = hijriClock;
        _watermark = watermark;
        _barcode = barcode;
    }

    public async Task<byte[]> RenderBrandingPreviewPngAsync(UpdateAuthorityBrandingRequest? draft, CancellationToken cancellationToken = default)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var current = await _branding.GetBrandingAsync(cancellationToken);
        var logo = await _branding.GetLogoAsync(cancellationToken);
        var (_, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var dlp = await _watermark.GetPolicyAsync(cancellationToken);

        var branding = MergeDraft(current, draft);
        var stampText = _watermark.FormatUserStampText("TR-PREV-0", "معاينة إدارية", hijriNow, "PREVIEW", dlp);
        var tiled = string.Equals(dlp.WatermarkMode, "MinimalFooterForExternalOfficial", StringComparison.OrdinalIgnoreCase)
            ? null
            : _watermark.RenderWatermarkGridTilePng(stampText, dlp, 595, 842);

        var headerCtx = new OfficialHeaderContext(
            GroupNameAr: branding.SubUnitHeaderAr,
            ReferenceNumber: "OUT-1448-00418",
            HijriDateText: hijriNow,
            GregorianDateText: utcNow.ToString("yyyy-MM-dd"),
            AttachmentsCount: 2,
            CompactA5: false,
            ShowFullLetterhead: true);

        var doc = QuestPDF.Fluent.Document.Create(container =>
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
                    page, branding, logo, tiled, stampText, cleanOfficialDelivery: false,
                    isMinimalFooter: string.Equals(dlp.WatermarkMode, "MinimalFooterForExternalOfficial", StringComparison.OrdinalIgnoreCase));

                page.Header().PaddingBottom(10).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("الأخوة / الجهة المخاطَبة المحترمون").FontFamily("Amiri").FontSize(14).Bold().FontColor("#111827");
                    col.Item().Text("الموضوع: معاينة حية ومطابقة للورقة الرسمية والتقارير المعتمدة")
                        .FontFamily("Amiri").FontSize(13.5f).Bold().FontColor(branding.PrimaryColorHex);
                    col.Item().Text("هذه المعاينة مولَّدة فعلياً من نفس محرك طباعة التقارير والخطابات الرسمية في الخادم (QuestPDF)، وتعكس فوراً أي تعديل على النصوص العربية أو الإنجليزية أو الشعار أو الألوان أو الفاصل المزدوج أو التذييل أو شفافية العلامة المائية.")
                        .FontFamily("Amiri").FontSize(12.5f).LineHeight(1.6f);
                    col.Item().PaddingTop(16).AlignLeft().Text("وتقبلوا خالص التحية والتقدير،،،")
                        .FontFamily("Amiri").FontSize(12.5f).Bold().FontColor(branding.DeepColorHex);
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(f, branding, null, $"معاينة مطابقة للطباعة · {stampText}", true));
            });
        });

        return PdfToFirstPagePng(doc.GeneratePdf(), dpi: 130);
    }

    public async Task<byte[]> RenderLetterTemplatePreviewPngAsync(LetterTemplatePreviewRequest draft, CancellationToken cancellationToken = default)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var branding = await _branding.GetBrandingAsync(cancellationToken);
        var logo = await _branding.GetLogoAsync(cancellationToken);
        var (_, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);

        var bodyRaw = string.IsNullOrWhiteSpace(draft.BodyTemplate)
            ? "الأخ/ {{RecipientTitle}} المحترم\nتحية طيبة وبعد،،،"
            : draft.BodyTemplate;
        var body = bodyRaw
            .Replace("{{RegistryNumber}}", "OUT-1448-00042", StringComparison.OrdinalIgnoreCase)
            .Replace("{{RecipientTitle}}", "مدير عام التخطيط المحترم", StringComparison.OrdinalIgnoreCase)
            .Replace("{{HijriDate}}", hijriNow, StringComparison.OrdinalIgnoreCase)
            .Replace("{{GregorianDate}}", utcNow.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{{Subject}}", draft.NameAr ?? "موضوع الخطاب الرسمي", StringComparison.OrdinalIgnoreCase)
            .Replace("{{Department}}", branding.SubUnitHeaderAr, StringComparison.OrdinalIgnoreCase);

        var qrPayload = _barcode.GenerateSignedQrPayload("OUT-1448-00042", 1448, utcNow);
        var qrPng = _barcode.GenerateQrPng(qrPayload, 4);
        var c128Png = _barcode.GenerateCode128Png("OUT-1448-00042", 200, 42);

        var headerCtx = new OfficialHeaderContext(
            GroupNameAr: branding.SubUnitHeaderAr,
            ReferenceNumber: "OUT-1448-00042",
            HijriDateText: hijriNow,
            GregorianDateText: utcNow.ToString("yyyy-MM-dd"),
            AttachmentsCount: 1,
            ShowFullLetterhead: true);

        var doc = QuestPDF.Fluent.Document.Create(container =>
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
                    page, branding, logo, null, null, cleanOfficialDelivery: true, isMinimalFooter: true);

                page.Header().PaddingBottom(10).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text($"الموضوع: {draft.NameAr ?? "معاينة قالب خطاب رسمي"}")
                        .FontFamily("Amiri").FontSize(13.5f).Bold().FontColor(branding.PrimaryColorHex);
                    foreach (var p in body.Replace("\r\n", "\n").Split('\n'))
                    {
                        if (string.IsNullOrWhiteSpace(p)) col.Item().Height(6);
                        else col.Item().Text(p).FontFamily("Amiri").FontSize(12.5f).LineHeight(1.6f);
                    }
                    if (!string.IsNullOrWhiteSpace(draft.FooterText))
                    {
                        col.Item().PaddingTop(12).Text(draft.FooterText)
                            .FontFamily("Amiri").FontSize(12).Bold().FontColor(branding.DeepColorHex);
                    }
                    col.Item().PaddingTop(16).Row(r =>
                    {
                        if (draft.ShowBarcodeByDefault)
                        {
                            r.ConstantItem(150).Column(vc =>
                            {
                                vc.Item().Height(58).Image(qrPng).FitArea();
                                vc.Item().PaddingTop(4).Height(22).Image(c128Png).FitArea();
                            });
                        }
                        else r.RelativeItem();

                        if (draft.RequiresOfficialSeal)
                        {
                            r.RelativeItem().AlignCenter().AlignMiddle().Text("(الختم الرسمي)")
                                .FontFamily("Alexandria").FontSize(8.5f).FontColor("#6B7280");
                        }
                    });
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(f, branding, draft.FooterText, "معاينة حية لقالب الخطاب الرسمي", true));
            });
        });

        return PdfToFirstPagePng(doc.GeneratePdf(), dpi: 130);
    }

    public async Task<byte[]> RenderReportPreviewPngAsync(string reportCode, ReportPreviewRequest? draft, CancellationToken cancellationToken = default)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var code = reportCode.Trim().ToUpperInvariant();
        var def = await _db.ReportDefinitions.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReportCode == code, cancellationToken);
        var defaultDef = ReportCatalogDefaults.GetDefaultDefinition(code);

        var branding = await _branding.GetBrandingAsync(cancellationToken);
        var logo = await _branding.GetLogoAsync(cancellationToken);
        var (_, hijriNow, utcNow, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);

        var title = !string.IsNullOrWhiteSpace(draft?.TitleAr) ? draft!.TitleAr!.Trim() : (def?.TitleAr ?? defaultDef?.TitleAr ?? code);
        var subtitle = !string.IsNullOrWhiteSpace(draft?.CustomSubtitleAr)
            ? draft!.CustomSubtitleAr!.Trim()
            : (!string.IsNullOrWhiteSpace(def?.CustomSubtitleAr) ? def!.CustomSubtitleAr! : (draft?.DescriptionAr ?? def?.DescriptionAr ?? defaultDef?.DescriptionAr ?? string.Empty));
        var orientation = !string.IsNullOrWhiteSpace(draft?.PageOrientation) ? draft!.PageOrientation! : (def?.PageOrientation ?? "Auto");
        var useLetterhead = draft?.UseAuthorityLetterhead ?? def?.UseAuthorityLetterhead ?? true;
        var colsJson = draft?.ColumnsConfigJson ?? def?.ColumnsConfigJson;
        var signJson = draft?.SignOffBlocksJson ?? def?.SignOffBlocksJson;

        var defaultCols = ReportCatalogDefaults.GetDefaultColumns(code);
        var cols = defaultCols.ToList();
        if (!string.IsNullOrWhiteSpace(colsJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ReportColumnConfigDto>>(colsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed is { Count: > 0 })
                {
                    cols = parsed.Where(c => c.Visible).OrderBy(c => c.Order).ToList();
                }
            }
            catch { /* keep default */ }
        }
        if (cols.Count == 0) cols = defaultCols.ToList();

        var signOffs = new List<ReportSignOffBlockDto>();
        if (!string.IsNullOrWhiteSpace(signJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ReportSignOffBlockDto>>(signJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed is not null) signOffs = parsed.Take(3).ToList();
            }
            catch { /* ignore */ }
        }

        var useLandscape = string.Equals(orientation, "Landscape", StringComparison.OrdinalIgnoreCase)
            || (!string.Equals(orientation, "Portrait", StringComparison.OrdinalIgnoreCase) && (cols.Count > 7 || code is "RPT-26" or "RPT-28"));

        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: string.IsNullOrWhiteSpace(subtitle) ? $"{code}: {title}" : $"{code}: {title} — {subtitle}",
            GroupNameAr: def?.GroupNameAr ?? defaultDef?.GroupNameAr ?? "التقارير الرسمية",
            ReferenceNumber: code,
            HijriDateText: hijriNow,
            GregorianDateText: utcNow.ToString("yyyy-MM-dd"),
            CompactA5: code == "RPT-22",
            ShowFullLetterhead: useLetterhead);

        var doc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(code == "RPT-22" ? PageSizes.A5 : (useLandscape ? PageSizes.A4.Landscape() : PageSizes.A4));
                page.Margin(22);
                page.ContentFromRightToLeft();
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily("Alexandria").FontSize(8.5f).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, null, null, cleanOfficialDelivery: true, isMinimalFooter: true);

                page.Header().PaddingBottom(8).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cDef =>
                        {
                            foreach (var c in cols)
                            {
                                cDef.RelativeColumn(c.WidthWeight > 0.2f ? c.WidthWeight : 1f);
                            }
                        });
                        table.Header(h =>
                        {
                            foreach (var c in cols)
                            {
                                h.Cell().Background(branding.PrimaryColorHex).Padding(5)
                                    .Text(c.LabelAr).Bold().FontSize(8).FontColor(Colors.White);
                            }
                        });
                        for (var r = 0; r < 3; r++)
                        {
                            var bg = r % 2 == 0 ? "#FFFFFF" : "#FBF9F5";
                            foreach (var c in cols)
                            {
                                table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Background(bg).Padding(4)
                                    .Text($"نموذج {r + 1}").FontSize(7.5f).FontColor("#64748B");
                            }
                        }
                    });

                    if (signOffs.Count > 0)
                    {
                        col.Item().PaddingTop(14).Row(sRow =>
                        {
                            sRow.Spacing(12);
                            foreach (var s in signOffs)
                            {
                                sRow.RelativeItem().BorderTop(1).BorderColor("#CBD5E1").PaddingTop(6).Column(sc =>
                                {
                                    sc.Item().Text(s.TitleAr).Bold().FontSize(8.5f).FontColor(branding.DeepColorHex);
                                    if (!string.IsNullOrWhiteSpace(s.SubtitleAr))
                                    {
                                        sc.Item().Text(s.SubtitleAr).FontSize(7.5f).FontColor("#6B7280");
                                    }
                                    sc.Item().PaddingTop(12).Text("التوقيع: ..........................").FontSize(7.5f).FontColor("#94A3B8");
                                });
                            }
                        });
                    }
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(f, branding, null, $"معاينة تخصيص التقرير {code}", true));
            });
        });

        return PdfToFirstPagePng(doc.GeneratePdf(), dpi: 130);
    }

    private static AuthorityBrandingDto MergeDraft(AuthorityBrandingDto current, UpdateAuthorityBrandingRequest? draft)
    {
        if (draft is null) return current;
        return current with
        {
            CountryHeaderLine1 = string.IsNullOrWhiteSpace(draft.CountryHeaderLine1) ? current.CountryHeaderLine1 : draft.CountryHeaderLine1.Trim(),
            MinistryHeaderLineAr = draft.MinistryHeaderLineAr?.Trim() ?? current.MinistryHeaderLineAr,
            AuthorityNameAr = string.IsNullOrWhiteSpace(draft.AuthorityNameAr) ? current.AuthorityNameAr : draft.AuthorityNameAr.Trim(),
            AuthorityShortNameAr = string.IsNullOrWhiteSpace(draft.AuthorityShortNameAr) ? current.AuthorityShortNameAr : draft.AuthorityShortNameAr.Trim(),
            SubUnitHeaderAr = draft.SubUnitHeaderAr?.Trim() ?? string.Empty,
            CountryHeaderEn = draft.CountryHeaderEn?.Trim() ?? current.CountryHeaderEn,
            MinistryHeaderEn = draft.MinistryHeaderEn?.Trim() ?? current.MinistryHeaderEn,
            AuthorityNameEn = draft.AuthorityNameEn?.Trim() ?? current.AuthorityNameEn,
            LeftHeaderTemplateAr = string.IsNullOrWhiteSpace(draft.LeftHeaderTemplateAr) ? current.LeftHeaderTemplateAr : draft.LeftHeaderTemplateAr.Trim(),
            FooterAddressLineAr = draft.FooterAddressLineAr?.Trim() ?? string.Empty,
            FooterContactLineAr = draft.FooterContactLineAr?.Trim() ?? string.Empty,
            WatermarkPatternTemplate = string.IsNullOrWhiteSpace(draft.WatermarkPatternTemplate) ? current.WatermarkPatternTemplate : draft.WatermarkPatternTemplate.Trim(),
            PrimaryColorHex = IsValidHex(draft.PrimaryColorHex) ? draft.PrimaryColorHex.Trim().ToUpperInvariant() : current.PrimaryColorHex,
            DeepColorHex = IsValidHex(draft.DeepColorHex) ? draft.DeepColorHex.Trim().ToUpperInvariant() : current.DeepColorHex,
            AccentGoldHex = IsValidHex(draft.AccentGoldHex) ? draft.AccentGoldHex.Trim().ToUpperInvariant() : current.AccentGoldHex,
            LogoHeightMm = Math.Clamp(draft.LogoHeightMm ?? current.LogoHeightMm, 20, 45),
            WatermarkLogoOpacity = Math.Clamp(draft.WatermarkLogoOpacity ?? current.WatermarkLogoOpacity, 0d, 0.20d),
            ShowWatermarkLogo = draft.ShowWatermarkLogo ?? current.ShowWatermarkLogo,
            ShowEmblemInLetterhead = draft.ShowEmblemInLetterhead,
            ShowDividerLine = draft.ShowDividerLine
        };
    }

    private static bool IsValidHex(string? s) =>
        !string.IsNullOrWhiteSpace(s) && System.Text.RegularExpressions.Regex.IsMatch(s.Trim(), "^#[0-9A-Fa-f]{6}$");

    private static byte[] PdfToFirstPagePng(byte[] pdfBytes, int dpi)
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            using var ms = new MemoryStream();
            PDFtoImage.Conversion.SavePng(ms, pdfBytes, new Index(0), null, new PDFtoImage.RenderOptions(Dpi: dpi));
            return ms.ToArray();
        }
        return [];
    }
}
