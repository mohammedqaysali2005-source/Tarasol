using System.Collections.Concurrent;
using System.Security;
using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SkiaSharp;
using Tarasol.Application.Common.Interfaces;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using OxColor = DocumentFormat.OpenXml.Wordprocessing.Color;

namespace Tarasol.Infrastructure.Reporting;

public sealed record OfficialHeaderContext(
    string? SubTitleAr = null,
    string? GroupNameAr = null,
    string? ReferenceNumber = null,
    string? HijriDateText = null,
    string? GregorianDateText = null,
    int? AttachmentsCount = null,
    string? CustomRightHeader = null,
    string? CustomLeftHeader = null,
    bool CompactA5 = false,
    bool ShowFullLetterhead = true);

/// <summary>
/// Single shared renderer for customizable organization identity
/// across QuestPDF reports, official letters, A5 receipt vouchers, signed PDFs, Word (DOCX), and Excel (XLSX).
/// Thermal ZPL labels are intentionally excluded.
/// </summary>
public static class OfficialDocumentTemplateBuilder
{
    private static readonly ConcurrentDictionary<string, byte[]> AlphaLogoCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte[]> ResizedPngCache = new(StringComparer.Ordinal);

    public static void RenderPdfBackgroundWatermarks(
        PageDescriptor page,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        byte[]? tiledGridPng,
        string? fallbackWatermarkText,
        bool cleanOfficialDelivery,
        bool isMinimalFooter)
    {
        var showLogoWm = branding.ShowWatermarkLogo && branding.WatermarkLogoOpacity > 0.001d && logo.Content.Length > 0;
        var logoWmPng = showLogoWm ? GetAlphaBlendedLogoPng(logo, branding.WatermarkLogoOpacity) : null;
        var hasDlpGrid = !cleanOfficialDelivery && !isMinimalFooter && tiledGridPng is { Length: > 0 };
        var hasFallbackText = !cleanOfficialDelivery && !isMinimalFooter && !hasDlpGrid && !string.IsNullOrWhiteSpace(fallbackWatermarkText);

        if (logoWmPng is null && !hasDlpGrid && !hasFallbackText)
        {
            return;
        }

        page.Background().Layers(layers =>
        {
            layers.PrimaryLayer().Element(bg =>
            {
                if (logoWmPng is { Length: > 0 })
                {
                    var wmSizeMm = 92f;
                    bg.AlignCenter().AlignMiddle()
                        .Width(wmSizeMm, Unit.Millimetre)
                        .Height(wmSizeMm, Unit.Millimetre)
                        .Image(logoWmPng)
                        .FitArea();
                }
            });

            if (hasDlpGrid)
            {
                layers.Layer().Image(tiledGridPng!).FitArea();
            }
            else if (hasFallbackText)
            {
                var wmColor = $"#1A{branding.AccentGoldHex.TrimStart('#')}";
                layers.Layer().AlignCenter().AlignMiddle().Rotate(-28)
                    .Text(fallbackWatermarkText!)
                    .FontFamily("Alexandria")
                    .FontSize(16)
                    .SemiBold()
                    .FontColor(wmColor);
            }
        });
    }

    public static void RenderPdfHeader(
        ColumnDescriptor hdr,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        OfficialHeaderContext ctx)
    {
        var primary = SafeHex(branding.PrimaryColorHex, "#0F4C4C");
        var deep = SafeHex(branding.DeepColorHex, "#0D3A34");
        var gold = SafeHex(branding.AccentGoldHex, "#C9A65B");

        var isCompact = ctx.CompactA5;
        var logoHeightMm = isCompact
            ? Math.Clamp(branding.LogoHeightMm * 0.62f, 16f, 20f)
            : Math.Clamp((float)branding.LogoHeightMm, 27f, 31f);

        if (ctx.ShowFullLetterhead)
        {
            var rightLines = !string.IsNullOrWhiteSpace(ctx.CustomRightHeader)
                ? ctx.CustomRightHeader.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                : BuildArabicLines(branding, ctx.GroupNameAr);

            hdr.Item().Row(row =>
            {
                row.RelativeItem(3.2f).AlignMiddle().Column(col =>
                {
                    if (!string.IsNullOrWhiteSpace(ctx.CustomRightHeader))
                    {
                        for (var i = 0; i < rightLines.Length; i++)
                        {
                            var color = i == 0 ? primary : (i == 1 ? gold : deep);
                            var size = isCompact ? (i == 2 ? 7.5f : 7f) : (i == 2 ? 10f : 9.5f);
                            col.Item().AlignCenter().Text(rightLines[i])
                                .FontFamily("Alexandria").Bold().FontSize(size).FontColor(color);
                        }
                    }
                    else
                    {
                        col.Item().AlignCenter().Text(branding.CountryHeaderLine1)
                            .FontFamily("Alexandria").Bold().FontSize(isCompact ? 7.2f : 9.5f).FontColor(primary);
                        if (!string.IsNullOrWhiteSpace(branding.MinistryHeaderLineAr))
                        {
                            col.Item().AlignCenter().Text(branding.MinistryHeaderLineAr)
                                .FontFamily("Alexandria").Bold().FontSize(isCompact ? 6.8f : 9f).FontColor(gold);
                        }
                        col.Item().AlignCenter().Text(branding.AuthorityNameAr)
                            .FontFamily("Alexandria").Bold().FontSize(isCompact ? 7.5f : 10f).FontColor(deep);
                        var subLine = !string.IsNullOrWhiteSpace(ctx.GroupNameAr) && !string.IsNullOrWhiteSpace(branding.SubUnitHeaderAr)
                            ? $"{branding.SubUnitHeaderAr} — {ctx.GroupNameAr}"
                            : (!string.IsNullOrWhiteSpace(branding.SubUnitHeaderAr) ? branding.SubUnitHeaderAr : ctx.GroupNameAr);
                        if (!string.IsNullOrWhiteSpace(subLine) && !isCompact)
                        {
                            col.Item().AlignCenter().Text(subLine)
                                .FontFamily("Alexandria").FontSize(7.5f).FontColor("#64748B");
                        }
                    }
                });

                if (branding.ShowEmblemInLetterhead && logo.Content.Length > 0)
                {
                    var boxWidthMm = logoHeightMm + 4f;
                    RenderPdfLogo(
                        row.ConstantItem(boxWidthMm, Unit.Millimetre)
                            .AlignCenter()
                            .AlignMiddle()
                            .Height(logoHeightMm, Unit.Millimetre),
                        logo);
                }

                row.RelativeItem(3.2f).ContentFromLeftToRight().AlignMiddle().Column(col =>
                {
                    if (!string.IsNullOrWhiteSpace(branding.CountryHeaderEn))
                    {
                        col.Item().AlignCenter().Text(branding.CountryHeaderEn)
                            .FontFamily("Alexandria").Bold().FontSize(isCompact ? 6.6f : 8.8f).FontColor(primary);
                    }
                    if (!string.IsNullOrWhiteSpace(branding.MinistryHeaderEn))
                    {
                        col.Item().AlignCenter().Text(branding.MinistryHeaderEn)
                            .FontFamily("Alexandria").Bold().FontSize(isCompact ? 6.2f : 8.2f).FontColor(gold);
                    }
                    if (!string.IsNullOrWhiteSpace(branding.AuthorityNameEn))
                    {
                        col.Item().AlignCenter().Text(branding.AuthorityNameEn)
                            .FontFamily("Alexandria").Bold().FontSize(isCompact ? 5.6f : 7.3f).FontColor(deep);
                    }
                });
            });
        }
        else
        {
            hdr.Item().Row(row =>
            {
                row.RelativeItem().AlignMiddle().Column(col =>
                {
                    col.Item().AlignCenter().Text(branding.AuthorityShortNameAr)
                        .FontFamily("Alexandria").Bold().FontSize(isCompact ? 8.5f : 10f).FontColor(primary);
                    if (!string.IsNullOrWhiteSpace(ctx.GroupNameAr))
                    {
                        col.Item().AlignCenter().Text(ctx.GroupNameAr)
                            .FontFamily("Alexandria").FontSize(isCompact ? 7f : 8f).FontColor("#64748B");
                    }
                });
            });
        }

        if (branding.ShowDividerLine)
        {
            hdr.Item().PaddingTop(isCompact ? 4 : 6).Height(isCompact ? 1.4f : 1.8f).Background(primary);
            hdr.Item().PaddingTop(isCompact ? 1.1f : 1.6f).Height(isCompact ? 0.9f : 1.2f).Background(gold);
        }

        // Metadata line: Reference Number | Hijri Date | Gregorian Date | Attachments (for letters)
        var metaParts = BuildMetaItems(branding, ctx);
        if (metaParts.Count > 0)
        {
            hdr.Item().PaddingTop(isCompact ? 3.5f : 5f).Row(meta =>
            {
                meta.Spacing(isCompact ? 3f : 6f);
                foreach (var part in metaParts)
                {
                    var weight = isCompact && part.Contains("المرجعي", StringComparison.Ordinal) ? 1.38f
                        : (isCompact && part.Contains("المرفقات", StringComparison.Ordinal) ? 0.68f : 1f);
                    meta.RelativeItem(weight).AlignCenter().Text(part)
                        .FontFamily("Alexandria").FontSize(isCompact ? 6.0f : 7.8f).FontColor("#1F2937");
                }
            });
        }

        if (!string.IsNullOrWhiteSpace(ctx.SubTitleAr))
        {
            hdr.Item().PaddingTop(isCompact ? 2.5f : 4f).AlignRight().Text(ctx.SubTitleAr)
                .FontFamily("Alexandria").Bold().FontSize(isCompact ? 8.5f : 9.5f).FontColor(primary);
        }
    }

    public static void RenderPdfFooter(
        IContainer container,
        AuthorityBrandingDto branding,
        string? customFooterText,
        string? traceLine,
        bool includePageNumbers = true)
    {
        var deep = SafeHex(branding.DeepColorHex, "#0D3A34");
        var gold = SafeHex(branding.AccentGoldHex, "#C9A65B");

        var officialLine = BuildOfficialFooterLine(branding, customFooterText);

        container.PaddingTop(6).BorderTop(1).BorderColor(gold).Row(row =>
        {
            row.RelativeItem(3.5f).Column(fc =>
            {
                if (!string.IsNullOrWhiteSpace(officialLine))
                {
                    fc.Item().Text(officialLine).FontFamily("Alexandria").FontSize(7.5f).FontColor(deep);
                }
                if (!string.IsNullOrWhiteSpace(traceLine))
                {
                    fc.Item().Text(traceLine).FontFamily("Alexandria").FontSize(6.6f).FontColor("#64748B");
                }
            });

            if (includePageNumbers)
            {
                row.RelativeItem(1).AlignLeft().AlignMiddle().Text(t =>
                {
                    t.Span("صفحة ").FontFamily("Alexandria").FontSize(7.5f).FontColor("#475569");
                    t.CurrentPageNumber().FontFamily("Alexandria").FontSize(7.5f).Bold().FontColor(deep);
                    t.Span(" من ").FontFamily("Alexandria").FontSize(7.5f).FontColor("#475569");
                    t.TotalPages().FontFamily("Alexandria").FontSize(7.5f).Bold().FontColor(deep);
                });
            }
        });
    }

    public static void RenderPdfLogo(IContainer container, BrandingLogoResult logo)
    {
        if (string.Equals(logo.ContentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase))
        {
            container.Svg(Encoding.UTF8.GetString(logo.Content));
        }
        else
        {
            container.Image(logo.Content).FitArea();
        }
    }

    public static void AppendDocxLetterhead(
        Body body,
        MainDocumentPart mainPart,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        OfficialHeaderContext ctx)
    {
        var primaryHex = SafeHex(branding.PrimaryColorHex, "#0F4C4C").TrimStart('#');
        var deepHex = SafeHex(branding.DeepColorHex, "#0D3A34").TrimStart('#');
        var goldHex = SafeHex(branding.AccentGoldHex, "#C9A65B").TrimStart('#');

        if (ctx.ShowFullLetterhead)
        {
            var table = new Table(
                new TableProperties(
                    new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
                    new TableBorders(
                        new TopBorder { Val = BorderValues.None },
                        new BottomBorder { Val = BorderValues.None },
                        new LeftBorder { Val = BorderValues.None },
                        new RightBorder { Val = BorderValues.None },
                        new InsideHorizontalBorder { Val = BorderValues.None },
                        new InsideVerticalBorder { Val = BorderValues.None }),
                    new BiDiVisual()));

            var tr = new TableRow();

            // Right cell (Arabic centered)
            var rightCell = new TableCell(new TableCellProperties(
                new TableCellWidth { Type = TableWidthUnitValues.Pct, Width = "2050" },
                new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
            if (!string.IsNullOrWhiteSpace(ctx.CustomRightHeader))
            {
                var lines = ctx.CustomRightHeader.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i < lines.Length; i++)
                {
                    var c = i == 0 ? primaryHex : (i == 1 ? goldHex : deepHex);
                    rightCell.AppendChild(CreateDocxParagraph(lines[i], true, "18", c, JustificationValues.Center, rtl: true));
                }
            }
            else
            {
                rightCell.AppendChild(CreateDocxParagraph(branding.CountryHeaderLine1, true, "19", primaryHex, JustificationValues.Center, rtl: true));
                if (!string.IsNullOrWhiteSpace(branding.MinistryHeaderLineAr))
                {
                    rightCell.AppendChild(CreateDocxParagraph(branding.MinistryHeaderLineAr, true, "18", goldHex, JustificationValues.Center, rtl: true));
                }
                rightCell.AppendChild(CreateDocxParagraph(branding.AuthorityNameAr, true, "20", deepHex, JustificationValues.Center, rtl: true));
                if (!string.IsNullOrWhiteSpace(branding.SubUnitHeaderAr))
                {
                    rightCell.AppendChild(CreateDocxParagraph(branding.SubUnitHeaderAr, false, "15", "64748B", JustificationValues.Center, rtl: true));
                }
            }
            tr.AppendChild(rightCell);

            // Center cell (unmodified logo at 27-31mm height)
            var centerCell = new TableCell(new TableCellProperties(
                new TableCellWidth { Type = TableWidthUnitValues.Pct, Width = "900" },
                new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
            if (branding.ShowEmblemInLetterhead && logo.Content.Length > 0)
            {
                var pngBytes = EnsurePngBytes(logo);
                if (pngBytes is { Length: > 0 })
                {
                    var imgPart = mainPart.AddImagePart(ImagePartType.Png);
                    using (var ms = new MemoryStream(pngBytes))
                    {
                        imgPart.FeedData(ms);
                    }
                    var relId = mainPart.GetIdOfPart(imgPart);
                    var targetHeightMm = Math.Clamp(branding.LogoHeightMm, 27, 31);
                    var drawing = CreateDocxImageDrawing(relId, pngBytes, targetHeightMm);
                    centerCell.AppendChild(new Paragraph(
                        new ParagraphProperties(new Justification { Val = JustificationValues.Center }, new SpacingBetweenLines { After = "0", Before = "0" }),
                        new Run(drawing)));
                }
                else
                {
                    centerCell.AppendChild(new Paragraph());
                }
            }
            else
            {
                centerCell.AppendChild(new Paragraph());
            }
            tr.AppendChild(centerCell);

            // Left cell (English centered LTR)
            var leftCell = new TableCell(new TableCellProperties(
                new TableCellWidth { Type = TableWidthUnitValues.Pct, Width = "2050" },
                new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
            if (!string.IsNullOrWhiteSpace(branding.CountryHeaderEn))
            {
                leftCell.AppendChild(CreateDocxParagraph(branding.CountryHeaderEn, true, "17", primaryHex, JustificationValues.Center, rtl: false));
            }
            if (!string.IsNullOrWhiteSpace(branding.MinistryHeaderEn))
            {
                leftCell.AppendChild(CreateDocxParagraph(branding.MinistryHeaderEn, true, "16", goldHex, JustificationValues.Center, rtl: false));
            }
            if (!string.IsNullOrWhiteSpace(branding.AuthorityNameEn))
            {
                leftCell.AppendChild(CreateDocxParagraph(branding.AuthorityNameEn, true, "14", deepHex, JustificationValues.Center, rtl: false));
            }
            tr.AppendChild(leftCell);

            table.AppendChild(tr);
            body.AppendChild(table);
        }
        else
        {
            body.AppendChild(CreateDocxParagraph(branding.AuthorityShortNameAr, true, "22", primaryHex, JustificationValues.Center, rtl: true));
        }

        if (branding.ShowDividerLine)
        {
            // Official double divider: primary (#0F4C4C) then gold (#C9A65B)
            body.AppendChild(new Paragraph(new ParagraphProperties(
                new SpacingBetweenLines { Before = "60", After = "20", Line = "20", LineRule = LineSpacingRuleValues.Exact },
                new ParagraphBorders(new BottomBorder { Val = BorderValues.Single, Size = 14, Space = 1, Color = primaryHex }))));
            body.AppendChild(new Paragraph(new ParagraphProperties(
                new SpacingBetweenLines { Before = "0", After = "80", Line = "20", LineRule = LineSpacingRuleValues.Exact },
                new ParagraphBorders(new BottomBorder { Val = BorderValues.Single, Size = 9, Space = 1, Color = goldHex }))));
        }

        var metaItems = BuildMetaItems(branding, ctx);
        if (metaItems.Count > 0)
        {
            var metaLine = string.Join("     |     ", metaItems);
            body.AppendChild(CreateDocxParagraph(metaLine, false, "16", "1F2937", JustificationValues.Center, rtl: true));
        }
    }

    public static HeaderPart BuildDocxHeaderWithWatermarks(
        MainDocumentPart mainPart,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        string stampText,
        bool cleanOfficialDelivery)
    {
        var headerPart = mainPart.AddNewPart<HeaderPart>();
        var primaryHex = SafeHex(branding.PrimaryColorHex, "#0F4C4C");

        var header = new Header();
        var para = new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "0", Before = "0" }));

        if (branding.ShowWatermarkLogo && branding.WatermarkLogoOpacity > 0.001d && logo.Content.Length > 0)
        {
            var wmPng = GetAlphaBlendedLogoPng(logo, branding.WatermarkLogoOpacity);
            if (wmPng is { Length: > 0 })
            {
                var wmImgPart = headerPart.AddImagePart(ImagePartType.Png);
                using (var ms = new MemoryStream(wmPng))
                {
                    wmImgPart.FeedData(ms);
                }
                var relId = headerPart.GetIdOfPart(wmImgPart);
                var wmXml =
                    "<w:r xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<w:pict>" +
                    "<v:shape id=\"TarasolLogoWm\" style=\"position:absolute;margin-left:0;margin-top:0;width:240pt;height:240pt;z-index:-251658241;mso-position-horizontal:center;mso-position-vertical:center;mso-position-horizontal-relative:page;mso-position-vertical-relative:page\" stroked=\"f\" filled=\"f\">" +
                    $"<v:imagedata r:id=\"{relId}\" o:title=\"OfficialWatermark\" />" +
                    "</v:shape></w:pict></w:r>";
                para.AppendChild(new Run(wmXml));
            }
        }

        if (!cleanOfficialDelivery && !string.IsNullOrWhiteSpace(stampText))
        {
            var safeStamp = SecurityElement.Escape(stampText) ?? string.Empty;
            var textWmXml =
                "<w:r xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">" +
                "<w:pict>" +
                "<v:shapetype id=\"_x0000_t136\" coordsize=\"21600,21600\" o:spt=\"136\" adj=\"10800\" path=\"m@7,l@8,m@5,21600l@6,21600e\"/>" +
                $"<v:shape id=\"PowerPlusWaterMarkObject\" o:spid=\"_x0000_s1025\" type=\"#_x0000_t136\" style=\"position:absolute;margin-left:0;margin-top:0;width:468pt;height:140pt;rotation:315;z-index:-251658240;mso-position-horizontal:center;mso-position-vertical:center;mso-position-horizontal-relative:page;mso-position-vertical-relative:page\" o:allowincell=\"f\" fillcolor=\"{primaryHex}\" stroked=\"f\">" +
                "<v:fill opacity=\"0.14\"/>" +
                $"<v:textpath style=\"font-family:&quot;Alexandria&quot;;font-size:1pt\" string=\"{safeStamp}\"/>" +
                "</v:shape></w:pict></w:r>";
            para.AppendChild(new Run(textWmXml));
        }

        header.AppendChild(para);
        headerPart.Header = header;
        return headerPart;
    }

    public static FooterPart BuildDocxFooter(
        MainDocumentPart mainPart,
        AuthorityBrandingDto branding,
        string? customFooterText,
        string? traceLine)
    {
        var deepHex = SafeHex(branding.DeepColorHex, "#0D3A34").TrimStart('#');
        var goldHex = SafeHex(branding.AccentGoldHex, "#C9A65B").TrimStart('#');
        var officialFooter = BuildOfficialFooterLine(branding, customFooterText);

        var footerPart = mainPart.AddNewPart<FooterPart>();
        var footer = new Footer();

        var topPara = CreateDocxParagraph(officialFooter, false, "15", deepHex, JustificationValues.Center, rtl: true);
        topPara.ParagraphProperties?.AppendChild(new ParagraphBorders(
            new TopBorder { Val = BorderValues.Single, Size = 6, Space = 4, Color = goldHex }));
        footer.AppendChild(topPara);

        if (!string.IsNullOrWhiteSpace(traceLine))
        {
            footer.AppendChild(CreateDocxParagraph(traceLine, false, "13", "64748B", JustificationValues.Center, rtl: false));
        }

        footerPart.Footer = footer;
        return footerPart;
    }

    public static int ApplyExcelLetterheadAndFooter(
        IXLWorksheet ws,
        int columnCount,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        OfficialHeaderContext ctx,
        string titleAr,
        string? subtitleAr,
        string traceLine)
    {
        var cols = Math.Max(6, columnCount);
        var primary = XLColor.FromHtml(SafeHex(branding.PrimaryColorHex, "#0F4C4C"));
        var deep = XLColor.FromHtml(SafeHex(branding.DeepColorHex, "#0D3A34"));
        var gold = XLColor.FromHtml(SafeHex(branding.AccentGoldHex, "#C9A65B"));

        ws.RightToLeft = true;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PagesWide = 1;
        ws.PageSetup.PagesTall = 0;

        var rightEnd = Math.Max(1, cols / 3);
        var centerStart = rightEnd + 1;
        var centerEnd = Math.Min(cols - 1, Math.Max(centerStart, cols - rightEnd));
        var leftStart = centerEnd + 1;

        ws.Row(1).Height = 20;
        ws.Row(2).Height = 18;
        ws.Row(3).Height = 20;
        ws.Row(4).Height = 8;

        // Right Arabic block (centered)
        ws.Range(1, 1, 1, rightEnd).Merge().Value = branding.CountryHeaderLine1;
        ws.Range(1, 1, 1, rightEnd).Style.Font.Bold = true;
        ws.Range(1, 1, 1, rightEnd).Style.Font.FontColor = primary;
        ws.Range(1, 1, 1, rightEnd).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Range(2, 1, 2, rightEnd).Merge().Value = branding.MinistryHeaderLineAr;
        ws.Range(2, 1, 2, rightEnd).Style.Font.Bold = true;
        ws.Range(2, 1, 2, rightEnd).Style.Font.FontColor = gold;
        ws.Range(2, 1, 2, rightEnd).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Range(3, 1, 3, rightEnd).Merge().Value = branding.AuthorityNameAr;
        ws.Range(3, 1, 3, rightEnd).Style.Font.Bold = true;
        ws.Range(3, 1, 3, rightEnd).Style.Font.FontColor = deep;
        ws.Range(3, 1, 3, rightEnd).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // Center Logo (unmodified PNG scaled nicely to ~54px height inside top header rows)
        if (branding.ShowEmblemInLetterhead && logo.Content.Length > 0)
        {
            var png = GetResizedLogoPng(logo, maxPx: 140);
            if (png is { Length: > 0 })
            {
                using var ms = new MemoryStream(png);
                var pic = ws.AddPicture(ms, "OfficialLogo")
                    .MoveTo(ws.Cell(1, centerStart), new System.Drawing.Point(8, 2));
                pic.WithSize(56, 56);
            }
        }

        // Left English block (centered)
        if (leftStart <= cols)
        {
            ws.Range(1, leftStart, 1, cols).Merge().Value = branding.CountryHeaderEn;
            ws.Range(1, leftStart, 1, cols).Style.Font.Bold = true;
            ws.Range(1, leftStart, 1, cols).Style.Font.FontColor = primary;
            ws.Range(1, leftStart, 1, cols).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(2, leftStart, 2, cols).Merge().Value = branding.MinistryHeaderEn;
            ws.Range(2, leftStart, 2, cols).Style.Font.Bold = true;
            ws.Range(2, leftStart, 2, cols).Style.Font.FontColor = gold;
            ws.Range(2, leftStart, 2, cols).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(3, leftStart, 3, cols).Merge().Value = branding.AuthorityNameEn;
            ws.Range(3, leftStart, 3, cols).Style.Font.Bold = true;
            ws.Range(3, leftStart, 3, cols).Style.Font.FontSize = 8.5;
            ws.Range(3, leftStart, 3, cols).Style.Font.FontColor = deep;
            ws.Range(3, leftStart, 3, cols).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Double divider row
        var divRange = ws.Range(4, 1, 4, cols);
        divRange.Style.Border.TopBorder = XLBorderStyleValues.Medium;
        divRange.Style.Border.TopBorderColor = primary;
        divRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        divRange.Style.Border.BottomBorderColor = gold;

        // Metadata line
        var metaLine = string.Join("   |   ", BuildMetaItems(branding, ctx));
        var metaRange = ws.Range(5, 1, 5, cols).Merge();
        metaRange.Value = metaLine;
        metaRange.Style.Font.FontSize = 9;
        metaRange.Style.Font.FontColor = XLColor.FromHtml("#334155");
        metaRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // Report title row
        var titleRange = ws.Range(6, 1, 6, cols).Merge();
        titleRange.Value = string.IsNullOrWhiteSpace(subtitleAr) ? titleAr : $"{titleAr} — {subtitleAr}";
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 11.5;
        titleRange.Style.Font.FontColor = primary;
        titleRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

        // Print header & official footer
        var officialFooter = BuildOfficialFooterLine(branding, null);
        ws.PageSetup.Header.Center.AddText($"{branding.CountryHeaderLine1} — {branding.AuthorityNameAr}");
        ws.PageSetup.Footer.Right.AddText(officialFooter);
        ws.PageSetup.Footer.Left.AddText($"{traceLine} | صفحة &P من &N");

        return 8; // Data table header row starts here
    }

    public static string BuildOfficialFooterLine(AuthorityBrandingDto branding, string? customFooterText)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(customFooterText))
        {
            parts.Add(customFooterText.Trim().Replace("\r\n", " — ").Replace('\n', ' '));
        }
        if (!string.IsNullOrWhiteSpace(branding.FooterAddressLineAr))
        {
            var main = branding.FooterAddressLineAr.Trim();
            if (!parts.Any(p => p.Contains(main, StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add(main);
            }
        }
        if (!string.IsNullOrWhiteSpace(branding.FooterContactLineAr))
        {
            parts.Add(branding.FooterContactLineAr.Trim());
        }
        return string.Join(" | ", parts);
    }

    private static string[] BuildArabicLines(AuthorityBrandingDto branding, string? groupName) =>
        new[] { branding.CountryHeaderLine1, branding.MinistryHeaderLineAr, branding.AuthorityNameAr, groupName ?? branding.SubUnitHeaderAr }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();

    private static List<string> BuildMetaItems(AuthorityBrandingDto branding, OfficialHeaderContext ctx)
    {
        if (!string.IsNullOrWhiteSpace(ctx.CustomLeftHeader))
        {
            var rendered = ctx.CustomLeftHeader
                .Replace("{{RegistryNumber}}", ctx.ReferenceNumber ?? "—", StringComparison.OrdinalIgnoreCase)
                .Replace("{{HijriDate}}", ctx.HijriDateText ?? "—", StringComparison.OrdinalIgnoreCase)
                .Replace("{{GregorianDate}}", ctx.GregorianDateText ?? "—", StringComparison.OrdinalIgnoreCase)
                .Replace("{{AttachmentsCount}}", ctx.AttachmentsCount?.ToString() ?? "0", StringComparison.OrdinalIgnoreCase);

            var lines = rendered.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
            if (ctx.AttachmentsCount.HasValue && !lines.Any(l => l.Contains("مرفق", StringComparison.Ordinal)))
            {
                lines.Add($"المرفقات: {ctx.AttachmentsCount.Value}");
            }
            return lines;
        }

        var items = new List<string>();
        if (!string.IsNullOrWhiteSpace(ctx.ReferenceNumber))
        {
            items.Add($"الرقم المرجعي: {ctx.ReferenceNumber}");
        }
        if (!string.IsNullOrWhiteSpace(ctx.HijriDateText))
        {
            var h = ctx.HijriDateText.Contains("هـ", StringComparison.Ordinal) ? ctx.HijriDateText : $"{ctx.HijriDateText} هـ";
            items.Add($"التاريخ الهجري: {h}");
        }
        if (!string.IsNullOrWhiteSpace(ctx.GregorianDateText))
        {
            var g = ctx.GregorianDateText.Contains('م') ? ctx.GregorianDateText : $"{ctx.GregorianDateText} م";
            items.Add($"الموافق: {g}");
        }
        if (ctx.AttachmentsCount.HasValue)
        {
            items.Add($"المرفقات: {ctx.AttachmentsCount.Value}");
        }
        return items;
    }

    private static byte[]? GetAlphaBlendedLogoPng(BrandingLogoResult logo, double opacity)
    {
        if (string.Equals(logo.ContentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var pct = Math.Clamp((int)Math.Round(opacity * 100), 1, 30);
        var key = $"{logo.ETag}:{pct}";
        return AlphaLogoCache.GetOrAdd(key, _ =>
        {
            try
            {
                using var src = SKBitmap.Decode(logo.Content);
                if (src is null) return [];

                const int maxDim = 640;
                var scale = Math.Min(1f, Math.Min((float)maxDim / src.Width, (float)maxDim / src.Height));
                var w = Math.Max(16, (int)Math.Round(src.Width * scale));
                var h = Math.Max(16, (int)Math.Round(src.Height * scale));

                using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
                var canvas = surface.Canvas;
                canvas.Clear(SKColors.Transparent);

                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    ColorFilter = SKColorFilter.CreateBlendMode(
                        new SKColor(255, 255, 255, (byte)Math.Clamp((int)Math.Round((pct / 100d) * 255), 2, 77)),
                        SKBlendMode.DstIn)
                };
                canvas.DrawBitmap(src, new SKRect(0, 0, w, h), paint);

                using var img = surface.Snapshot();
                using var encoded = img.Encode(SKEncodedImageFormat.Png, 90);
                return encoded.ToArray();
            }
            catch
            {
                return [];
            }
        });
    }

    private static byte[]? EnsurePngBytes(BrandingLogoResult logo)
    {
        if (string.Equals(logo.ContentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return GetResizedLogoPng(logo, maxPx: 420);
    }

    private static byte[]? GetResizedLogoPng(BrandingLogoResult logo, int maxPx)
    {
        if (string.Equals(logo.ContentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var key = $"{logo.ETag}:px{maxPx}";
        return ResizedPngCache.GetOrAdd(key, _ =>
        {
            try
            {
                using var src = SKBitmap.Decode(logo.Content);
                if (src is null) return logo.Content;

                var scale = Math.Min(1f, Math.Min((float)maxPx / src.Width, (float)maxPx / src.Height));
                var w = Math.Max(16, (int)Math.Round(src.Width * scale));
                var h = Math.Max(16, (int)Math.Round(src.Height * scale));
                using var resized = src.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear));
                using var img = SKImage.FromBitmap(resized ?? src);
                using var encoded = img.Encode(SKEncodedImageFormat.Png, 95);
                return encoded.ToArray();
            }
            catch
            {
                return logo.Content;
            }
        });
    }

    private static Drawing CreateDocxImageDrawing(string relationshipId, byte[] pngBytes, int targetHeightMm)
    {
        long cy = targetHeightMm * 36000L; // 1 mm = 36,000 EMU
        long cx = cy;
        try
        {
            var bounds = SKBitmap.DecodeBounds(pngBytes);
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                cx = (long)Math.Round(cy * ((double)bounds.Width / bounds.Height));
            }
        }
        catch { /* square fallback */ }

        return new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = cx, Cy = cy },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = 1U, Name = "OfficialLogo" },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = 0U, Name = "logo.png" },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = cx, Cy = cy }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });
    }

    private static Paragraph CreateDocxParagraph(string text, bool bold, string halfPts, string hexColor, JustificationValues align, bool rtl)
    {
        var rp = new RunProperties(
            new RunFonts { Ascii = "Alexandria", HighAnsi = "Alexandria", ComplexScript = "Amiri" },
            new FontSize { Val = halfPts },
            new FontSizeComplexScript { Val = halfPts },
            new OxColor { Val = hexColor.TrimStart('#') });
        if (rtl) rp.AppendChild(new RightToLeftText());
        if (bold)
        {
            rp.AppendChild(new Bold());
            rp.AppendChild(new BoldComplexScript());
        }

        var pp = new ParagraphProperties(
            new Justification { Val = align },
            new SpacingBetweenLines { Before = "0", After = "20", Line = "240", LineRule = LineSpacingRuleValues.Auto });
        if (rtl) pp.AppendChild(new BiDi());

        return new Paragraph(pp, new Run(rp, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static string SafeHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var t = hex.Trim();
        return t.StartsWith('#') && t.Length == 7 ? t : fallback;
    }
}
