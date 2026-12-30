using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Tarasol.Desktop.Wpf.Services;

public sealed record ZipArchiveEntryPayload(
    string FileName,
    byte[] Content,
    string ExpectedSha256,
    string? OriginalSha256 = null,
    string? DeliveredSha256 = null,
    string? TraceEventCode = null);

/// <summary>
/// Renders PDF/image documents to frozen WPF BitmapImages and creates SHA-256 verified ZIP bundles.
/// </summary>
public static class DocumentRenderHelper
{
    public static int GetPdfPageCount(byte[] pdfBytes) =>
        PDFtoImage.Conversion.GetPageCount(pdfBytes);

    public static BitmapImage RenderDocumentPage(byte[] fileBytes, string mimeOrFileName, int zeroBasedPage = 0, int dpi = 150)
    {
        var isPdf = mimeOrFileName.Contains("pdf", StringComparison.OrdinalIgnoreCase)
                    || (fileBytes.Length >= 4 && fileBytes[0] == '%' && fileBytes[1] == 'P' && fileBytes[2] == 'D' && fileBytes[3] == 'F');

        using var ms = new MemoryStream();
        if (isPdf)
        {
            PDFtoImage.Conversion.SavePng(ms, fileBytes, new Index(Math.Max(0, zeroBasedPage)), null, new PDFtoImage.RenderOptions(Dpi: dpi));
            ms.Position = 0;
        }
        else
        {
            ms.Write(fileBytes, 0, fileBytes.Length);
            ms.Position = 0;
        }

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = ms;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapImage BytesToBitmapImage(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static string ComputeSha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static byte[] CreateVerifiedZipArchive(
        string boxNumber,
        IReadOnlyList<ZipArchiveEntryPayload> files,
        string exportedByUsername,
        string? exportedByForensicCode = null)
    {
        using var zipStream = new MemoryStream();
        WriteVerifiedZipArchive(zipStream, boxNumber, files, exportedByUsername, exportedByForensicCode);
        return zipStream.ToArray();
    }

    public static void WriteVerifiedZipArchive(
        Stream destination,
        string boxNumber,
        IReadOnlyList<ZipArchiveEntryPayload> files,
        string exportedByUsername,
        string? exportedByForensicCode = null)
    {
        var manifestEntries = new List<object>();

        using (var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true))
        {
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var actualSha = ComputeSha256Hex(f.Content);
                if (!string.IsNullOrWhiteSpace(f.ExpectedSha256) &&
                    !string.Equals(actualSha, f.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"تم كشف عدم تطابق بصمة SHA-256 للملف: {f.FileName}");
                }

                var entryName = f.FileName;
                var idx = 1;
                while (!seenNames.Add(entryName))
                {
                    var nameOnly = Path.GetFileNameWithoutExtension(f.FileName);
                    var ext = Path.GetExtension(f.FileName);
                    entryName = $"{nameOnly}_{idx++}{ext}";
                }

                var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
                using (var entryStream = entry.Open())
                {
                    entryStream.Write(f.Content, 0, f.Content.Length);
                }

                manifestEntries.Add(new
                {
                    fileName = entryName,
                    sizeBytes = f.Content.Length,
                    sha256 = actualSha,
                    originalSha256 = f.OriginalSha256 ?? actualSha,
                    deliveredSha256 = f.DeliveredSha256 ?? actualSha,
                    traceEventCode = f.TraceEventCode,
                    verified = true
                });
            }

            var manifestJson = JsonSerializer.Serialize(new
            {
                archiveBoxNumber = boxNumber,
                exportedBy = exportedByUsername,
                exportedByForensicCode = exportedByForensicCode ?? "TR-SYS0-0",
                exportedAtUtc = DateTimeOffset.UtcNow,
                totalFiles = manifestEntries.Count,
                files = manifestEntries
            }, new JsonSerializerOptions { WriteIndented = true });

            var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
            using var writer = new StreamWriter(manifestEntry.Open());
            writer.Write(manifestJson);
        }
    }

    public static bool PrintPdf(byte[] pdfBytes, string documentTitle)
    {
        if (pdfBytes is null || pdfBytes.Length == 0) return false;
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return false;

        var pageSize = new Size(dlg.PrintableAreaWidth > 0 ? dlg.PrintableAreaWidth : 793.7, dlg.PrintableAreaHeight > 0 ? dlg.PrintableAreaHeight : 1122.5);
        var paginator = new PdfBitmapPaginator(pdfBytes, pageSize);
        dlg.PrintDocument(paginator, string.IsNullOrWhiteSpace(documentTitle) ? "مستند تراسل" : documentTitle);
        return true;
    }

    public static bool PrintDocument(byte[] fileBytes, string mimeOrFileName, string documentTitle)
    {
        if (fileBytes is null || fileBytes.Length == 0) return false;
        var isPdf = mimeOrFileName.Contains("pdf", StringComparison.OrdinalIgnoreCase)
                    || (fileBytes.Length >= 4 && fileBytes[0] == '%' && fileBytes[1] == 'P' && fileBytes[2] == 'D' && fileBytes[3] == 'F');
        if (isPdf) return PrintPdf(fileBytes, documentTitle);

        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return false;
        var bmp = BytesToBitmapImage(fileBytes);
        var pageSize = new Size(dlg.PrintableAreaWidth > 0 ? dlg.PrintableAreaWidth : 793.7, dlg.PrintableAreaHeight > 0 ? dlg.PrintableAreaHeight : 1122.5);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var scale = Math.Min(pageSize.Width / Math.Max(1, bmp.PixelWidth), pageSize.Height / Math.Max(1, bmp.PixelHeight));
            var drawW = bmp.PixelWidth * scale;
            var drawH = bmp.PixelHeight * scale;
            dc.DrawImage(bmp, new Rect((pageSize.Width - drawW) / 2, (pageSize.Height - drawH) / 2, drawW, drawH));
        }
        dlg.PrintVisual(visual, string.IsNullOrWhiteSpace(documentTitle) ? "مستند تراسل" : documentTitle);
        return true;
    }

    private sealed class PdfBitmapPaginator : DocumentPaginator
    {
        private readonly byte[] _pdfBytes;
        private readonly int _pageCount;
        private Size _pageSize;

        public PdfBitmapPaginator(byte[] pdfBytes, Size pageSize)
        {
            _pdfBytes = pdfBytes;
            _pageSize = pageSize;
            _pageCount = Math.Max(1, GetPdfPageCount(pdfBytes));
        }

        public override bool IsPageCountValid => true;
        public override int PageCount => _pageCount;
        public override Size PageSize { get => _pageSize; set => _pageSize = value; }
        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var bmp = RenderDocumentPage(_pdfBytes, "application/pdf", pageNumber, dpi: 200);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(bmp, new Rect(0, 0, _pageSize.Width, _pageSize.Height));
            }
            return new DocumentPage(visual, _pageSize, new Rect(_pageSize), new Rect(_pageSize));
        }
    }
}
