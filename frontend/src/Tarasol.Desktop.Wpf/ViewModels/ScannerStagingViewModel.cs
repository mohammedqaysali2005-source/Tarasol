using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed partial class ScannedPageItem : ObservableObject
{
    public ScannedPageItem(int pageNumber, string filePath, BitmapImage thumbnail)
    {
        PageNumber = pageNumber;
        FilePath = filePath;
        Thumbnail = thumbnail;
    }

    [ObservableProperty]
    private int _pageNumber;

    [ObservableProperty]
    private string _filePath;

    [ObservableProperty]
    private BitmapImage _thumbnail;

    [ObservableProperty]
    private string _tags = string.Empty;
}

/// <summary>
/// In-Card Hardware Scanner (WIA 2.0) Modal ViewModel (Phase 3).
/// Replaces standalone staging batches UI: scan -> preview -> delete/rotate/reorder -> save -> return to card attachments.
/// Cleans up all unencrypted temporary scan files on save, cancel, or page removal (M4-S03).
/// </summary>
public sealed partial class ScannerStagingViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly IScannerDeviceService _scanner;
    private readonly ISessionContext _session;
    private readonly List<string> _trackedTempPaths = [];

    [ObservableProperty]
    private ScannerDeviceInfo? _selectedDevice;

    [ObservableProperty]
    private int _selectedDpi = 200;

    [ObservableProperty]
    private string _selectedColorMode = "Color";

    [ObservableProperty]
    private AttachmentScanMode _selectedScanMode = AttachmentScanMode.MultiPage;

    [ObservableProperty]
    private ScannedPageItem? _selectedPage;

    [ObservableProperty]
    private Guid? _targetCorrespondenceId;

    [ObservableProperty]
    private string _targetRegistryNumber = string.Empty;

    public ObservableCollection<ScannerDeviceInfo> Devices { get; } = [];
    public ObservableCollection<ScannedPageItem> ScannedPages { get; } = [];
    public bool HasUnsavedPages => ScannedPages.Count > 0;

    public int[] DpiOptions { get; } = [150, 200, 300];
    public string[] ColorModes { get; } = ["Color", "Grayscale", "BlackAndWhite"];

    public string TargetHeaderDisplay => string.IsNullOrWhiteSpace(TargetRegistryNumber)
        ? "مسح ضوئي للمعاملة"
        : $"المعاملة: {TargetRegistryNumber}";

    public event EventHandler? CloseRequested;
    public event EventHandler<Guid>? PagesSaved;

    public ScannerStagingViewModel(ITarasolApiClient api, IScannerDeviceService scanner, ISessionContext session)
    {
        _api = api;
        _scanner = scanner;
        _session = session;
        ScannedPages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasUnsavedPages));
    }

    partial void OnTargetRegistryNumberChanged(string value) => OnPropertyChanged(nameof(TargetHeaderDisplay));

    public Task OpenForCorrespondenceAsync(Guid correspondenceId, string registryNumber)
    {
        CleanupTrackedTempFiles();
        ScannedPages.Clear();
        SelectedPage = null;
        ClearMessages();
        TargetCorrespondenceId = correspondenceId;
        TargetRegistryNumber = registryNumber;
        SelectedScanMode = AttachmentScanMode.MultiPage;
        DiscoverScanners();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void CloseModal()
    {
        CleanupTrackedTempFiles();
        ScannedPages.Clear();
        SelectedPage = null;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void DiscoverScanners()
    {
        Devices.Clear();
        foreach (var d in _scanner.DiscoverDevices())
        {
            Devices.Add(d);
        }
        SelectedDevice = Devices.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AcquireFromHardwareAsync()
    {
        if (SelectedDevice is null)
        {
            DiscoverScanners();
        }
        if (SelectedDevice is null || !SelectedDevice.IsHardwareWia)
        {
            await ImportFilesFromDiskAsync();
            return;
        }

        await RunSafeAsync(async () =>
        {
            var files = await _scanner.AcquireFromWiaAsync(SelectedDevice.DeviceId, SelectedDpi, SelectedColorMode);
            _trackedTempPaths.AddRange(files);
            await AppendImagesToWorkspaceAsync(files);
        }, "تم سحب المستند من الماسح الضوئي بنجاح.");
    }

    [RelayCommand]
    public async Task ImportFilesFromDiskAsync()
    {
        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "مستندات الماسح (PDF / PNG / JPG / TIFF)|*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff",
            Title = "استيراد صفحات للمسح الضوئي"
        };
        if (dlg.ShowDialog() != true || dlg.FileNames.Length == 0) return;

        await LoadLocalFilesIntoWorkspaceAsync(dlg.FileNames);
    }

    public async Task LoadLocalFilesIntoWorkspaceAsync(IEnumerable<string> paths)
    {
        await RunSafeAsync(async () =>
        {
            var normalizedImages = await _scanner.NormalizeInputFilesToImagesAsync(paths, SelectedDpi);
            _trackedTempPaths.AddRange(normalizedImages);
            await AppendImagesToWorkspaceAsync(normalizedImages);
        });
    }

    [RelayCommand]
    private async Task RotateSelected90Async()
    {
        if (SelectedPage is null) return;
        await RunSafeAsync(async () =>
        {
            var oldPath = SelectedPage.FilePath;
            var newPath = await _scanner.RotateImage90Async(oldPath);
            _trackedTempPaths.Add(newPath);
            var bytes = await File.ReadAllBytesAsync(newPath);
            SelectedPage.FilePath = newPath;
            SelectedPage.Thumbnail = DocumentRenderHelper.BytesToBitmapImage(bytes);
            _scanner.CleanupTempFiles([oldPath]);
            _trackedTempPaths.Remove(oldPath);
        });
    }

    [RelayCommand]
    private void MoveSelectedUp()
    {
        if (SelectedPage is null) return;
        var idx = ScannedPages.IndexOf(SelectedPage);
        if (idx <= 0) return;
        ScannedPages.Move(idx, idx - 1);
        RenumberPages();
    }

    [RelayCommand]
    private void RemoveSelectedPage()
    {
        if (SelectedPage is null) return;
        var removedPath = SelectedPage.FilePath;
        ScannedPages.Remove(SelectedPage);
        _scanner.CleanupTempFiles([removedPath]);
        _trackedTempPaths.Remove(removedPath);
        SelectedPage = ScannedPages.FirstOrDefault();
        RenumberPages();
    }

    [RelayCommand]
    public async Task AttachDirectlyToCorrespondenceAsync()
    {
        if (ScannedPages.Count == 0 || !TargetCorrespondenceId.HasValue || TargetCorrespondenceId.Value == Guid.Empty)
        {
            ErrorMessage = "امسح أو استورد صفحة واحدة على الأقل قبل الحفظ.";
            return;
        }

        var corrId = TargetCorrespondenceId.Value;
        var generatedFiles = new List<string>();
        var savedOk = await RunSafeAsync(async () =>
        {
            // M4-B01: MultiPage ("ملف مدمج (PDF)") merges ALL pages into a single PDF file
            if (SelectedScanMode == AttachmentScanMode.SinglePage)
            {
                var uploadedIdx = 0;
                while (ScannedPages.Count > 0)
                {
                    var page = ScannedPages[0];
                    await _api.UploadAttachmentAsync(corrId, page.FilePath, AttachmentScanMode.SinglePage, 1, uploadedIdx == 0);
                    // M4-B10: remove each page right after upload succeeds so retries never duplicate uploaded pages
                    var pathToDelete = page.FilePath;
                    ScannedPages.RemoveAt(0);
                    _scanner.CleanupTempFiles([pathToDelete]);
                    _trackedTempPaths.Remove(pathToDelete);
                    uploadedIdx++;
                }
                RenumberPages();
            }
            else
            {
                var rawPaths = ScannedPages.Select(p => p.FilePath).ToList();
                var mergedPdf = await _scanner.MergeImagesToSinglePdfAsync(rawPaths);
                generatedFiles.Add(mergedPdf);
                await _api.UploadAttachmentAsync(corrId, mergedPdf, AttachmentScanMode.MultiPage, rawPaths.Count, true);
                CleanupTrackedTempFiles();
                ScannedPages.Clear();
                SelectedPage = null;
            }
        }, "تم حفظ المرفق الممسوح بنجاح.");

        _scanner.CleanupTempFiles(generatedFiles);
        if (savedOk)
        {
            CleanupTrackedTempFiles();
            PagesSaved?.Invoke(this, corrId);
        }
    }

    private void CleanupTrackedTempFiles()
    {
        if (_trackedTempPaths.Count == 0 && ScannedPages.Count == 0) return;
        var all = _trackedTempPaths.Concat(ScannedPages.Select(p => p.FilePath)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _scanner.CleanupTempFiles(all);
        _trackedTempPaths.Clear();
    }

    private async Task AppendImagesToWorkspaceAsync(IReadOnlyList<string> imagePaths)
    {
        foreach (var path in imagePaths)
        {
            var bytes = await File.ReadAllBytesAsync(path);
            var isPdf = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                        || (bytes.Length >= 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F');

            if (isPdf)
            {
                var pageCount = Math.Max(1, DocumentRenderHelper.GetPdfPageCount(bytes));
                for (var p = 0; p < pageCount; p++)
                {
                    var thumb = DocumentRenderHelper.RenderDocumentPage(bytes, "application/pdf", p, dpi: 135);
                    var tempPng = Path.Combine(Path.GetTempPath(), $"tarasol-scan-pdf-{Guid.NewGuid():N}-p{p + 1}.png");
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(thumb));
                    await using (var fs = File.Create(tempPng))
                    {
                        encoder.Save(fs);
                    }
                    _trackedTempPaths.Add(tempPng);
                    ScannedPages.Add(new ScannedPageItem(ScannedPages.Count + 1, tempPng, thumb));
                }
            }
            else
            {
                var thumb = DocumentRenderHelper.BytesToBitmapImage(bytes);
                ScannedPages.Add(new ScannedPageItem(ScannedPages.Count + 1, path, thumb));
            }
        }
        SelectedPage ??= ScannedPages.FirstOrDefault();
    }

    private void RenumberPages()
    {
        for (var i = 0; i < ScannedPages.Count; i++)
        {
            ScannedPages[i].PageNumber = i + 1;
        }
    }
}
