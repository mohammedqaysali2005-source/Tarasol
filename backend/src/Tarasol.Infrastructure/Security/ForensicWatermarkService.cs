using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;

namespace Tarasol.Infrastructure.Security;

public sealed class ForensicWatermarkService : IForensicWatermarkService
{
    private readonly TarasolDbContext _db;

    public ForensicWatermarkService(TarasolDbContext db)
    {
        _db = db;
    }

    public async Task<DlpWatermarkPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default)
    {
        var keys = new[] { "Dlp.WatermarkMode", "Dlp.GridTileOpacity", "Dlp.WatermarkGridDensity" };
        var settings = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var mode = settings.TryGetValue("Dlp.WatermarkMode", out var m) && !string.IsNullOrWhiteSpace(m)
            ? m.Trim()
            : "TraceCodeOnly";

        var opacity = 0.14d;
        if (settings.TryGetValue("Dlp.GridTileOpacity", out var opStr) &&
            double.TryParse(opStr, System.Globalization.CultureInfo.InvariantCulture, out var parsedOp))
        {
            opacity = Math.Clamp(parsedOp, 0.06d, 0.25d);
        }

        var density = settings.TryGetValue("Dlp.WatermarkGridDensity", out var dStr) && !string.IsNullOrWhiteSpace(dStr)
            ? dStr.Trim()
            : "4x6";

        var (cols, rows) = ParseGridDensity(density);
        return new DlpWatermarkPolicyDto(mode, opacity, $"{cols}x{rows}", cols, rows);
    }

    public string FormatUserStampText(
        string forensicTraceCode,
        string? fullNameAr,
        string hijriDateText,
        string? eventCode,
        DlpWatermarkPolicyDto policy)
    {
        var code = string.IsNullOrWhiteSpace(forensicTraceCode) ? "TR-SYS0-0" : forensicTraceCode.Trim().ToUpperInvariant();
        var evtPart = string.IsNullOrWhiteSpace(eventCode) ? string.Empty : $" · {eventCode}";

        return policy.WatermarkMode switch
        {
            "TraceCodeAndName" when !string.IsNullOrWhiteSpace(fullNameAr)
                => $"REF:{code} · {fullNameAr.Trim()} · {hijriDateText}{evtPart}",
            "MinimalFooterForExternalOfficial"
                => $"REF:{code} · {hijriDateText}",
            _ => $"REF:{code} · {hijriDateText}{evtPart}"
        };
    }

    public byte[] RenderWatermarkGridTilePng(
        string stampText,
        DlpWatermarkPolicyDto policy,
        int pageWidthPt = 595,
        int pageHeightPt = 842)
    {
        var scale = 2;
        var width = Math.Max(200, pageWidthPt * scale);
        var height = Math.Max(200, pageHeightPt * scale);

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        DrawTiledWatermark(canvas, width, height, stampText, policy, baseFontSizePx: 20f);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    public async Task<StampedDocumentResult> StampAttachmentAsync(
        byte[] decryptedOriginalBytes,
        string fileName,
        string mimeType,
        string originalSha256,
        string traceEventCode,
        string forensicTraceCode,
        string? fullNameAr,
        string hijriDateText,
        CancellationToken cancellationToken = default)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var policy = await GetPolicyAsync(cancellationToken);
        var stampText = FormatUserStampText(forensicTraceCode, fullNameAr, hijriDateText, traceEventCode, policy);
        var safeMime = string.IsNullOrWhiteSpace(mimeType) ? "application/octet-stream" : mimeType;

        var isPdf = safeMime.Contains("pdf", StringComparison.OrdinalIgnoreCase)
                    || fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                    || (decryptedOriginalBytes.Length >= 4
                        && decryptedOriginalBytes[0] == '%'
                        && decryptedOriginalBytes[1] == 'P'
                        && decryptedOriginalBytes[2] == 'D'
                        && decryptedOriginalBytes[3] == 'F');

        if (isPdf)
        {
            var stampedPdf = StampPdfAttachment(
                decryptedOriginalBytes, fileName, safeMime, originalSha256, traceEventCode, forensicTraceCode, stampText, policy);
            var deliveredSha = Convert.ToHexString(SHA256.HashData(stampedPdf));
            return new StampedDocumentResult(stampedPdf, "application/pdf", originalSha256, deliveredSha, traceEventCode, forensicTraceCode);
        }

        var isImage = safeMime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".tif", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith(".tiff", StringComparison.OrdinalIgnoreCase);

        if (isImage)
        {
            var (stampedImg, actualMime) = StampImageAttachment(
                decryptedOriginalBytes, safeMime, fileName, originalSha256, traceEventCode, forensicTraceCode, stampText, policy);
            var deliveredSha = Convert.ToHexString(SHA256.HashData(stampedImg));
            return new StampedDocumentResult(stampedImg, actualMime, originalSha256, deliveredSha, traceEventCode, forensicTraceCode);
        }

        var fallbackSha = Convert.ToHexString(SHA256.HashData(decryptedOriginalBytes));
        return new StampedDocumentResult(decryptedOriginalBytes, safeMime, originalSha256, fallbackSha, traceEventCode, forensicTraceCode);
    }

    private static byte[] StampPdfAttachment(
        byte[] pdfBytes,
        string fileName,
        string _,
        string originalSha256,
        string traceEventCode,
        string forensicTraceCode,
        string stampText,
        DlpWatermarkPolicyDto policy)
    {
        var stampedPages = new List<(byte[] PngBytes, float WidthPt, float HeightPt)>();

        var isMinimalFooter = string.Equals(policy.WatermarkMode, "MinimalFooterForExternalOfficial", StringComparison.OrdinalIgnoreCase);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                var pageCount = PDFtoImage.Conversion.GetPageCount(pdfBytes);
                if (pageCount < 1)
                {
                    throw new DomainRuleException("BR-WATERMARK-FAILED", "تعذر قراءة صفحات ملف PDF لتطبيق العلامة المائية الأمنية.");
                }
                for (var i = 0; i < pageCount; i++)
                {
                    using var pageBmp = PDFtoImage.Conversion.ToImage(
                        pdfBytes,
                        new Index(i),
                        null,
                        new PDFtoImage.RenderOptions(Dpi: 180));

                    var width = Math.Max(1, pageBmp.Width);
                    var height = Math.Max(1, pageBmp.Height);

                    using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
                    var canvas = surface.Canvas;
                    canvas.Clear(SKColors.White);
                    canvas.DrawBitmap(pageBmp, 0, 0);

                    if (!isMinimalFooter)
                    {
                        var proportionalFont = Math.Max(18f, Math.Min(width, height) / 48f);
                        DrawTiledWatermark(canvas, width, height, stampText, policy, proportionalFont);
                    }

                    using var image = surface.Snapshot();
                    using var encoded = image.Encode(SKEncodedImageFormat.Png, 90);
                    stampedPages.Add((encoded.ToArray(), width * 72f / 180f, height * 72f / 180f));
                }
            }
            catch (DomainRuleException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new DomainRuleException("BR-WATERMARK-FAILED", $"تعذر تطبيق العلامة المائية الأمنية على المستند؛ تم إيقاف التسليم حمايةً للوثيقة. ({ex.GetType().Name})");
            }
        }

        if (stampedPages.Count == 0)
        {
            throw new DomainRuleException("BR-WATERMARK-FAILED", "تعذر تجهيز صفحات المستند لتطبيق العلامة المائية الأمنية.");
        }

        var doc = Document.Create(container =>
        {
            foreach (var p in stampedPages)
            {
                container.Page(page =>
                {
                    page.Size(p.WidthPt, p.HeightPt, Unit.Point);
                    page.Margin(0);
                    page.Content().Image(p.PngBytes).FitArea();
                    page.Footer().PaddingHorizontal(14).PaddingBottom(6).Row(r =>
                    {
                        r.RelativeItem().Text($"REF:{forensicTraceCode} | TRACE:{traceEventCode} | ORIG:{originalSha256[..Math.Min(12, originalSha256.Length)]}")
                            .FontFamily("Alexandria")
                            .FontSize(7.5f)
                            .FontColor("#475569");
                    });
                });
            }
        });

        doc.WithMetadata(new DocumentMetadata
        {
            Title = fileName,
            Author = forensicTraceCode,
            Creator = "Tarasol DLP Forensic Stamping Engine",
            Subject = "Tarasol Stamped Attachment",
            Keywords = $"TraceCode={forensicTraceCode}; Event={traceEventCode}; OrigSha={originalSha256}"
        });

        return doc.GeneratePdf();
    }

    private static (byte[] Bytes, string ContentType) StampImageAttachment(
        byte[] imageBytes,
        string mimeType,
        string fileName,
        string originalSha256,
        string traceEventCode,
        string forensicTraceCode,
        string stampText,
        DlpWatermarkPolicyDto policy)
    {
        SKBitmap? bitmap;
        try
        {
            bitmap = SKBitmap.Decode(imageBytes);
        }
        catch (Exception ex)
        {
            throw new DomainRuleException("BR-WATERMARK-FAILED", $"تعذر فك ترميز الصورة لتطبيق العلامة المائية الأمنية؛ تم إيقاف التسليم حمايةً للوثيقة. ({ex.GetType().Name})");
        }
        using var ownedBitmap = bitmap;
        if (ownedBitmap is null)
        {
            throw new DomainRuleException("BR-WATERMARK-FAILED", "تعذر فك ترميز الصورة لتطبيق العلامة المائية الأمنية؛ تم إيقاف التسليم حمايةً للوثيقة.");
        }

        var width = Math.Max(1, ownedBitmap.Width);
        var height = Math.Max(1, ownedBitmap.Height);

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.DrawBitmap(ownedBitmap, 0, 0);

        if (string.Equals(policy.WatermarkMode, "MinimalFooterForExternalOfficial", StringComparison.OrdinalIgnoreCase))
        {
            var footerH = Math.Max(22, height / 28);
            using var barPaint = new SKPaint { Color = new SKColor(255, 255, 255, 200), Style = SKPaintStyle.Fill };
            canvas.DrawRect(0, height - footerH, width, footerH, barPaint);
            var typeface = SKTypeface.FromFamilyName("Alexandria", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
            using var font = new SKFont(typeface, Math.Max(10f, footerH * 0.52f));
            using var txtPaint = new SKPaint { Color = new SKColor(17, 75, 67, 210), IsAntialias = true };
            canvas.DrawText($"{stampText} | TRACE:{traceEventCode}", 12, height - footerH * 0.30f, SKTextAlign.Left, font, txtPaint);
        }
        else
        {
            var proportionalFont = Math.Max(14f, width / 42f);
            DrawTiledWatermark(canvas, width, height, stampText, policy, proportionalFont);
        }

        var isJpeg = mimeType.Contains("jpeg", StringComparison.OrdinalIgnoreCase)
                     || mimeType.Contains("jpg", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);

        using var snapshot = surface.Snapshot();
        if (isJpeg)
        {
            using var jpgData = snapshot.Encode(SKEncodedImageFormat.Jpeg, 92);
            return (jpgData.ToArray(), "image/jpeg");
        }

        using var pngData = snapshot.Encode(SKEncodedImageFormat.Png, 95);
        var metaPayload = $"TraceCode={forensicTraceCode};Event={traceEventCode};OrigSha={originalSha256}";
        var pngWithText = InjectPngTextChunk(pngData.ToArray(), "TarasolForensicTrace", metaPayload);
        return (pngWithText, "image/png");
    }

    private static void DrawTiledWatermark(
        SKCanvas canvas,
        int width,
        int height,
        string stampText,
        DlpWatermarkPolicyDto policy,
        float baseFontSizePx)
    {
        var alphaByte = (byte)Math.Clamp((int)Math.Round(policy.GridTileOpacity * 255), 14, 72);
        var haloAlpha = (byte)Math.Clamp((int)Math.Round(alphaByte * 0.72), 10, 56);

        var typeface = SKTypeface.FromFamilyName("Alexandria", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                       ?? SKTypeface.Default;

        using var font = new SKFont(typeface, baseFontSizePx);
        using var haloPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, haloAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.2f, baseFontSizePx * 0.12f)
        };
        using var fillPaint = new SKPaint
        {
            Color = new SKColor(17, 75, 67, alphaByte),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        var cols = Math.Max(2, policy.GridCols);
        var rows = Math.Max(3, policy.GridRows);
        var stepX = (float)width / cols;
        var stepY = (float)height / rows;

        for (var r = -1; r <= rows + 1; r++)
        {
            var offsetX = (r % 2 == 0) ? 0f : stepX * 0.45f;
            for (var c = -1; c <= cols + 1; c++)
            {
                var cx = (c + 0.5f) * stepX + offsetX;
                var cy = (r + 0.5f) * stepY;

                canvas.Save();
                canvas.Translate(cx, cy);
                canvas.RotateDegrees(-28f);
                canvas.DrawText(stampText, 0, 0, SKTextAlign.Center, font, haloPaint);
                canvas.DrawText(stampText, 0, 0, SKTextAlign.Center, font, fillPaint);
                canvas.Restore();
            }
        }
    }

    private static (int Cols, int Rows) ParseGridDensity(string density)
    {
        var parts = density.Split(['x', 'X', '*', '×'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && int.TryParse(parts[0], out var cols) && int.TryParse(parts[1], out var rows))
        {
            return (Math.Clamp(cols, 2, 8), Math.Clamp(rows, 3, 10));
        }
        return (4, 6);
    }

    private static byte[] InjectPngTextChunk(byte[] pngBytes, string keyword, string value)
    {
        // Insert tEXt chunk cleanly right before trailing IEND (12 bytes: 00 00 00 00 'I' 'E' 'N' 'D' AE 42 60 82)
        if (pngBytes.Length < 20) return pngBytes;

        ReadOnlySpan<byte> iendSig = [0x49, 0x45, 0x4E, 0x44];
        var iendPos = pngBytes.AsSpan().LastIndexOf(iendSig);
        if (iendPos < 4) return pngBytes;

        var insertAt = iendPos - 4;
        var keyBytes = Encoding.Latin1.GetBytes(keyword);
        var valBytes = Encoding.UTF8.GetBytes(value);
        var dataLen = keyBytes.Length + 1 + valBytes.Length;

        var chunk = new byte[12 + dataLen];
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(0, 4), dataLen);
        chunk[4] = (byte)'t';
        chunk[5] = (byte)'E';
        chunk[6] = (byte)'X';
        chunk[7] = (byte)'t';
        keyBytes.CopyTo(chunk.AsSpan(8));
        chunk[8 + keyBytes.Length] = 0;
        valBytes.CopyTo(chunk.AsSpan(8 + keyBytes.Length + 1));

        var crc = ComputeCrc32(chunk.AsSpan(4, 4 + dataLen));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + dataLen, 4), crc);

        var output = new byte[pngBytes.Length + chunk.Length];
        Buffer.BlockCopy(pngBytes, 0, output, 0, insertAt);
        Buffer.BlockCopy(chunk, 0, output, insertAt, chunk.Length);
        Buffer.BlockCopy(pngBytes, insertAt, output, insertAt + chunk.Length, pngBytes.Length - insertAt);
        return output;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
