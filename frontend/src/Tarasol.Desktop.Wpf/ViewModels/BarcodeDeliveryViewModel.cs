using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed record ScannedDeliveryRow(string RegistryNumber, short? HijriYear, bool IsValid, string MessageAr, DateTime ScannedAt);

/// <summary>
/// SCR-22 Barcode/QR Labels, Thermal ZPL Spooler Printing & Keyboard-Wedge Batch QR Verification ViewModel.
/// </summary>
public sealed partial class BarcodeDeliveryViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;

    [ObservableProperty]
    private CorrespondenceListItemDto? _selectedCorrespondence;

    [ObservableProperty]
    private string _selectedSizeCode = "LBL-50X25";

    [ObservableProperty]
    private string? _selectedPrinterName;

    [ObservableProperty]
    private BitmapImage? _code128Image;

    [ObservableProperty]
    private BitmapImage? _qrImage;

    [ObservableProperty]
    private string _zplPreviewText = string.Empty;

    [ObservableProperty]
    private string _qrScannerInput = string.Empty;

    [ObservableProperty]
    private string _lastScanFeedback = "جاهز لقراءة رمز QR عبر قارئ الباركود (Enter)";

    [ObservableProperty]
    private VerifySignatureResponseDto? _documentVerificationResult;

    [ObservableProperty]
    private string _verifiedPdfFileName = string.Empty;

    [ObservableProperty]
    private string _documentVerificationSummary = string.Empty;

    public ObservableCollection<CorrespondenceListItemDto> Correspondences { get; } = [];
    public ObservableCollection<string> InstalledPrinters { get; } = [];
    public ObservableCollection<ScannedDeliveryRow> ScannedBatch { get; } = [];

    public string[] LabelSizes { get; } = ["LBL-50X25", "LBL-70X35"];

    public BarcodeDeliveryViewModel(ITarasolApiClient api)
    {
        _api = api;
    }

    partial void OnSelectedCorrespondenceChanged(CorrespondenceListItemDto? value)
    {
        if (value is not null && !IsBusy) _ = RefreshBarcodesAsync();
    }

    partial void OnSelectedSizeCodeChanged(string value)
    {
        if (SelectedCorrespondence is not null && !IsBusy) _ = RefreshBarcodesAsync();
    }

    [RelayCommand]
    public async Task LoadAsync(Guid? preselectedId = null)
    {
        InstalledPrinters.Clear();
        foreach (var p in RawPrinterHelper.ListInstalledPrinters()) InstalledPrinters.Add(p);
        SelectedPrinterName ??= InstalledPrinters.FirstOrDefault();

        await RunSafeAsync(async () =>
        {
            var result = await _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 35 });
            Correspondences.Clear();
            foreach (var c in result.Items) Correspondences.Add(c);

            SelectedCorrespondence = preselectedId.HasValue
                ? Correspondences.FirstOrDefault(c => c.Id == preselectedId.Value) ?? Correspondences.FirstOrDefault()
                : Correspondences.FirstOrDefault();

            if (SelectedCorrespondence is not null)
            {
                await LoadBarcodesCoreAsync(SelectedCorrespondence.Id);
            }
        });
    }

    [RelayCommand]
    private async Task RefreshBarcodesAsync()
    {
        if (SelectedCorrespondence is null) return;
        await RunSafeAsync(() => LoadBarcodesCoreAsync(SelectedCorrespondence.Id));
    }

    private async Task LoadBarcodesCoreAsync(Guid id)
    {
        var c128Task = _api.GetCode128PngAsync(id);
        var qrTask = _api.GetQrPngAsync(id);
        var zplTask = _api.GetZplLabelAsync(id, SelectedSizeCode);
        await Task.WhenAll(c128Task, qrTask, zplTask);

        Code128Image = DocumentRenderHelper.BytesToBitmapImage(c128Task.Result);
        QrImage = DocumentRenderHelper.BytesToBitmapImage(qrTask.Result);
        ZplPreviewText = zplTask.Result;
    }

    [RelayCommand]
    private void PrintZplToSpooler()
    {
        if (string.IsNullOrWhiteSpace(SelectedPrinterName) || string.IsNullOrWhiteSpace(ZplPreviewText))
        {
            ErrorMessage = "اختر طابعة حرارية وتأكد من توليد كود ZPL أولاً.";
            return;
        }

        var sent = RawPrinterHelper.SendRawZpl(SelectedPrinterName, ZplPreviewText);
        if (sent)
        {
            SuccessMessage = $"تم إرسال ملصق ZPL ({SelectedSizeCode}) إلى الطابعة: {SelectedPrinterName}";
        }
        else
        {
            ErrorMessage = "تعذر إرسال المهمة للطابعة الحرارية المحددة.";
        }
    }

    [RelayCommand]
    private async Task SaveZplFileAsync()
    {
        if (string.IsNullOrWhiteSpace(ZplPreviewText)) return;
        var dlg = new SaveFileDialog { FileName = $"{SelectedCorrespondence?.RegistryNumber.Replace('/', '-') ?? "label"}.zpl", Filter = "ZPL Label (*.zpl)|*.zpl" };
        if (dlg.ShowDialog() == true)
        {
            await File.WriteAllTextAsync(dlg.FileName, ZplPreviewText);
            SuccessMessage = $"تم حفظ ملف الملصق الحراري ZPL: {dlg.FileName}";
        }
    }

    [RelayCommand]
    private async Task VerifyScannedQrAsync()
    {
        if (string.IsNullOrWhiteSpace(QrScannerInput)) return;

        await RunSafeAsync(async () =>
        {
            var resp = await _api.VerifyQrAsync(QrScannerInput.Trim(), rejectForged: false);
            LastScanFeedback = resp.MessageAr;
            ScannedBatch.Insert(0, new ScannedDeliveryRow(
                resp.RegistryNumber ?? "غير صالح",
                resp.HijriYear,
                resp.IsValid,
                resp.MessageAr,
                DateTime.Now));

            if (!resp.IsValid)
            {
                ErrorMessage = resp.MessageAr;
            }
            QrScannerInput = string.Empty;
        });
    }

    [RelayCommand]
    private async Task ExportDeliveryManifestPdfAsync()
    {
        await RunSafeAsync(async () =>
        {
            var regNums = ScannedBatch
                .Select(s => s.RegistryNumber)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var filters = new ReportFilterRequestDto
            {
                RegistryNumbers = regNums.Count > 0 ? regNums : null
            };
            var file = await _api.GenerateReportAsync("RPT-10", ReportOutputFormat.Pdf, filters);
            var dlg = new SaveFileDialog { FileName = file.FileName, Filter = "PDF Document (*.pdf)|*.pdf" };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, file.Content);
                SuccessMessage = $"تم إصدار كشف التسليم (RPT-10): {dlg.FileName}";
            }
        });
    }

    [RelayCommand]
    private async Task VerifyUploadedSignedPdfAsync()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "ملفات PDF الموقّعة|*.pdf",
            Title = "اختيار ملف PDF للتحقق من سلامة التوقيع الإلكتروني PKI"
        };
        if (dlg.ShowDialog() != true) return;

        await RunSafeAsync(async () =>
        {
            DocumentVerificationResult = null;
            DocumentVerificationSummary = string.Empty;
            VerifiedPdfFileName = Path.GetFileName(dlg.FileName);

            var res = await _api.VerifySignedDocumentAsync(dlg.FileName, null);
            DocumentVerificationResult = res;

            var signerLine = string.IsNullOrWhiteSpace(res.SignerNameAr)
                ? string.Empty
                : $" | الموقّع: {res.SignerNameAr} ({res.SignerTitleAr})";
            var actingLine = string.IsNullOrWhiteSpace(res.ActingForNameAr)
                ? string.Empty
                : $" | بالإنابة عن: {res.ActingForNameAr}";
            var serialLine = string.IsNullOrWhiteSpace(res.CertificateSerial)
                ? string.Empty
                : $" | الشهادة: {res.CertificateSerial}";

            DocumentVerificationSummary = $"{res.MessageAr}{signerLine}{actingLine}{serialLine}";
            if (res.Tampered || !res.IsValid)
            {
                ErrorMessage = DocumentVerificationSummary;
            }
            else
            {
                SuccessMessage = DocumentVerificationSummary;
            }
        });
    }
}
