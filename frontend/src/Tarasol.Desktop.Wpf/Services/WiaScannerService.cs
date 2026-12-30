using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Tarasol.Desktop.Wpf.Services;

public sealed record ScannerDeviceInfo(string DeviceId, string Name, string Manufacturer, bool IsHardwareWia);

public interface IScannerDeviceService
{
    IReadOnlyList<ScannerDeviceInfo> DiscoverDevices();
    Task<IReadOnlyList<string>> AcquireFromWiaAsync(string deviceId, int dpi, string colorMode, CancellationToken ct = default);
    Task<IReadOnlyList<string>> NormalizeInputFilesToImagesAsync(IEnumerable<string> inputPaths, int dpi = 200, CancellationToken ct = default);
    Task<string> RotateImage90Async(string imagePath, CancellationToken ct = default);
    Task<string> MergeImagesToSinglePdfAsync(IReadOnlyList<string> imagePaths, CancellationToken ct = default);
    Task<string> ConvertSingleImageToPdfAsync(string imagePath, CancellationToken ct = default);
    void CleanupTempFiles(IEnumerable<string> paths);
}

/// <summary>
/// Discovers WIA 2.0 scanners dynamically via COM, extracts PDF pages via PDFtoImage,
/// rotates images and generates real PDF files via SkiaSharp.
/// </summary>
public sealed class WiaScannerService : IScannerDeviceService
{
    private static readonly string TempScanDir = Path.Combine(Path.GetTempPath(), "TarasolScans");

    public WiaScannerService()
    {
        Directory.CreateDirectory(TempScanDir);
    }

    public IReadOnlyList<ScannerDeviceInfo> DiscoverDevices()
    {
        var list = new List<ScannerDeviceInfo>();
        object? manager = null;
        try
        {
            var managerType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (managerType is not null)
            {
                manager = Activator.CreateInstance(managerType);
                if (manager is not null)
                {
                    dynamic dynManager = manager;
                    dynamic deviceInfos = dynManager.DeviceInfos;
                    try
                    {
                        foreach (dynamic info in deviceInfos)
                        {
                            try
                            {
                                int devType = (int)info.Type;
                                if (devType == 1)
                                {
                                    string id = (string)info.DeviceID;
                                    string name = TryReadWiaProperty(info.Properties, "Name") ?? "ماسح ضوئي WIA";
                                    string mfg = TryReadWiaProperty(info.Properties, "Manufacturer") ?? "WIA 2.0";
                                    list.Add(new ScannerDeviceInfo(id, name, mfg, true));
                                }
                            }
                            catch
                            {
                                // Ignore malformed device entry
                            }
                            finally
                            {
                                ReleaseComSafe(info);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseComSafe(deviceInfos);
                    }
                }
            }
        }
        catch
        {
            // COM/WIA unavailable on current workstation
        }
        finally
        {
            ReleaseComSafe(manager);
        }

        if (list.Count == 0)
        {
            list.Add(new ScannerDeviceInfo("FILE-IMPORT", "استيراد ملفات وصور الماسح (لا يوجد جهاز WIA متصل)", "المحلي", false));
        }

        return list;
    }

    public Task<IReadOnlyList<string>> AcquireFromWiaAsync(string deviceId, int dpi, string colorMode, CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<string>>(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId == "FILE-IMPORT")
            {
                return [];
            }

            var managerType = Type.GetTypeFromProgID("WIA.DeviceManager")
                ?? throw new InvalidOperationException("خدمة WIA 2.0 غير متوفرة على هذا الجهاز.");
            dynamic manager = Activator.CreateInstance(managerType)
                ?? throw new InvalidOperationException("تعذر تهيئة WIA DeviceManager.");
            dynamic? deviceInfos = null;
            dynamic? targetInfo = null;
            dynamic? device = null;
            dynamic? item = null;
            dynamic? imageFile = null;
            try
            {
                deviceInfos = manager.DeviceInfos;
                foreach (dynamic info in deviceInfos)
                {
                    if (string.Equals((string)info.DeviceID, deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        targetInfo = info;
                        break;
                    }
                    ReleaseComSafe(info);
                }

                if (targetInfo is null)
                {
                    throw new InvalidOperationException("تعذر العثور على الماسح المحدد. تأكد من توصيله وتشغيله.");
                }

                device = targetInfo.Connect();
                item = device.Items[1];
                TrySetWiaProperty(item.Properties, "Horizontal Resolution", dpi);
                TrySetWiaProperty(item.Properties, "Vertical Resolution", dpi);
                TrySetWiaProperty(item.Properties, "Current Intent", colorMode switch
                {
                    "Grayscale" => 2,
                    "BlackAndWhite" => 4,
                    _ => 1
                });

                imageFile = item.Transfer("{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}");
                var outPath = Path.Combine(TempScanDir, $"scan-{Guid.NewGuid():N}.png");
                imageFile.SaveFile(outPath);
                return [outPath];
            }
            finally
            {
                ReleaseComSafe(imageFile);
                ReleaseComSafe(item);
                ReleaseComSafe(device);
                ReleaseComSafe(targetInfo);
                ReleaseComSafe(deviceInfos);
                ReleaseComSafe(manager);
            }
        }, ct);
    }

    public async Task<IReadOnlyList<string>> NormalizeInputFilesToImagesAsync(IEnumerable<string> inputPaths, int dpi = 200, CancellationToken ct = default)
    {
        var results = new List<string>();
        foreach (var path in inputPaths)
        {
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(path)) continue;

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".pdf")
            {
                var pdfBytes = await File.ReadAllBytesAsync(path, ct);
                var pages = PDFtoImage.Conversion.GetPageCount(pdfBytes);
                for (var p = 0; p < pages; p++)
                {
                    ct.ThrowIfCancellationRequested();
                    var pageOut = Path.Combine(TempScanDir, $"pdfpage-{Guid.NewGuid():N}.png");
                    await using var fs = File.Create(pageOut);
                    PDFtoImage.Conversion.SavePng(fs, pdfBytes, new Index(p), null, new PDFtoImage.RenderOptions(Dpi: dpi));
                    results.Add(pageOut);
                }
            }
            else
            {
                var copyPath = Path.Combine(TempScanDir, $"img-{Guid.NewGuid():N}.png");
                using var srcBmp = SKBitmap.Decode(path) ?? throw new InvalidOperationException($"تعذر قراءة الصورة: {Path.GetFileName(path)}");
                using var img = SKImage.FromBitmap(srcBmp);
                using var data = img.Encode(SKEncodedImageFormat.Png, 95);
                await File.WriteAllBytesAsync(copyPath, data.ToArray(), ct);
                results.Add(copyPath);
            }
        }
        return results;
    }

    public async Task<string> RotateImage90Async(string imagePath, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var orig = SKBitmap.Decode(imagePath) ?? throw new InvalidOperationException("تعذر فتح الصورة للتدوير.");
        using var rotated = new SKBitmap(orig.Height, orig.Width);
        using (var canvas = new SKCanvas(rotated))
        {
            canvas.Translate(rotated.Width, 0);
            canvas.RotateDegrees(90);
            canvas.DrawBitmap(orig, 0, 0);
        }
        var outPath = Path.Combine(TempScanDir, $"rot-{Guid.NewGuid():N}.png");
        using var img = SKImage.FromBitmap(rotated);
        using var data = img.Encode(SKEncodedImageFormat.Png, 95);
        await File.WriteAllBytesAsync(outPath, data.ToArray(), ct);
        return outPath;
    }

    public async Task<string> MergeImagesToSinglePdfAsync(IReadOnlyList<string> imagePaths, CancellationToken ct = default)
    {
        if (imagePaths.Count == 0)
        {
            throw new InvalidOperationException("لا توجد صفحات ممسوحة للدمج.");
        }

        var outPath = Path.Combine(TempScanDir, $"merged-{Guid.NewGuid():N}.pdf");
        await Task.Run(() =>
        {
            using var stream = File.Create(outPath);
            using var doc = SKDocument.CreatePdf(stream);
            foreach (var imgPath in imagePaths)
            {
                ct.ThrowIfCancellationRequested();
                using var bmp = SKBitmap.Decode(imgPath);
                if (bmp is null) continue;
                using var page = doc.BeginPage(bmp.Width, bmp.Height);
                page.DrawBitmap(bmp, 0, 0);
                doc.EndPage();
            }
            doc.Close();
        }, ct);

        return outPath;
    }

    public Task<string> ConvertSingleImageToPdfAsync(string imagePath, CancellationToken ct = default) =>
        MergeImagesToSinglePdfAsync([imagePath], ct);

    public void CleanupTempFiles(IEnumerable<string> paths)
    {
        var tempRoot = Path.GetFullPath(TempScanDir);
        var tempRootSep = tempRoot.EndsWith(Path.DirectorySeparatorChar) ? tempRoot : tempRoot + Path.DirectorySeparatorChar;
        foreach (var p in paths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            try
            {
                var full = Path.GetFullPath(p);
                // M4-S03: delete ONLY files owned by TempScanDir (never user-selected external files)
                if (full.StartsWith(tempRootSep, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    private static void ReleaseComSafe(object? comObj)
    {
        if (comObj is not null && Marshal.IsComObject(comObj))
        {
            try { Marshal.FinalReleaseComObject(comObj); } catch { }
        }
    }

    private static string? TryReadWiaProperty(dynamic properties, string propName)
    {
        try
        {
            foreach (dynamic prop in properties)
            {
                if (string.Equals((string)prop.Name, propName, StringComparison.OrdinalIgnoreCase))
                {
                    return prop.get_Value()?.ToString();
                }
            }
        }
        catch
        {
            // Ignore unreadable property
        }
        return null;
    }

    private static void TrySetWiaProperty(dynamic properties, string propName, object val)
    {
        try
        {
            foreach (dynamic prop in properties)
            {
                if (string.Equals((string)prop.Name, propName, StringComparison.OrdinalIgnoreCase))
                {
                    prop.set_Value(val);
                    return;
                }
            }
        }
        catch
        {
            // Ignore unsupported hardware property
        }
    }
}
