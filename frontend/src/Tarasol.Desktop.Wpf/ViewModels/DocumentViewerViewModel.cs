using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-20 Encrypted Vault Document Viewer with PDFtoImage, Zoom/Rotate, SHA-256 footer, live watermark & audited in-app printing (no local save).
/// </summary>
public sealed partial class DocumentViewerViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    private byte[]? _currentFileBytes;
    private string _currentMimeOrName = string.Empty;
    private Guid? _activeSignedSignatureId;
    private bool _suppressAutoLoad;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    private CorrespondenceListItemDto? _selectedCorrespondence;

    [ObservableProperty]
    private CorrespondenceAttachmentDto? _selectedAttachment;

    [ObservableProperty]
    private BitmapImage? _renderedPageImage;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _totalPages = 1;

    [ObservableProperty]
    private double _zoomScale = 1.0;

    [ObservableProperty]
    private double _rotationAngle;

    [ObservableProperty]
    private string _verifiedSha256Display = "—";

    [ObservableProperty]
    private string _watermarkText = string.Empty;

    [ObservableProperty]
    private double _watermarkOpacity = 0.18;

    [ObservableProperty]
    private string? _activeDocumentTitle;

    private string _watermarkMode = "TraceCodeOnly";

    public ObservableCollection<CorrespondenceListItemDto> Correspondences { get; } = [];
    public ObservableCollection<CorrespondenceAttachmentDto> Attachments { get; } = [];

    public DocumentViewerViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public bool CanPrint => _session.HasPermission("Correspondence.Export") || _session.HasPermission("Reports.Export");
    public string PageCounterDisplay => $"صفحة {CurrentPage} من {TotalPages}";

    partial void OnSelectedCorrespondenceChanged(CorrespondenceListItemDto? value)
    {
        if (!_suppressAutoLoad && value is not null)
        {
            _ = LoadCorrespondenceAttachmentsAsync(value.Id, autoRenderFirst: true);
        }
    }

    partial void OnSelectedAttachmentChanged(CorrespondenceAttachmentDto? value)
    {
        if (!_suppressAutoLoad && value is not null)
        {
            _ = LoadAndRenderAttachmentAsync(value);
        }
    }

    [RelayCommand]
    public Task LoadAsync(Guid? correspondenceId = null) => LoadCoreAsync(correspondenceId, null);

    public Task LoadAttachmentAsync(Guid correspondenceId, Guid attachmentId) => LoadCoreAsync(correspondenceId, attachmentId);

    private async Task LoadCoreAsync(Guid? correspondenceId, Guid? attachmentId)
    {
        _activeSignedSignatureId = null;
        ActiveDocumentTitle = null;
        OnPropertyChanged(nameof(CanPrint));
        await RefreshDlpPolicyAsync();
        RefreshWatermark();
        await RunSafeAsync(async () =>
        {
            var list = await _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 100 });
            _suppressAutoLoad = true;
            try
            {
                Correspondences.Clear();
                foreach (var c in list.Items) Correspondences.Add(c);

                var target = correspondenceId.HasValue
                    ? Correspondences.FirstOrDefault(c => c.Id == correspondenceId.Value)
                    : Correspondences.FirstOrDefault(c => c.AttachmentCount > 0) ?? Correspondences.FirstOrDefault();

                SelectedCorrespondence = target;
            }
            finally
            {
                _suppressAutoLoad = false;
            }

            if (SelectedCorrespondence is not null)
            {
                await LoadCorrespondenceAttachmentsAsync(SelectedCorrespondence.Id, autoRenderFirst: true, targetAttachmentId: attachmentId);
            }
        });
    }

    public async Task LoadSignedPdfAsync(Guid signatureId, string displayTitle, Guid? correspondenceId = null)
    {
        OnPropertyChanged(nameof(CanPrint));
        await RefreshDlpPolicyAsync();
        RefreshWatermark();
        await RunSafeAsync(async () =>
        {
            _activeSignedSignatureId = signatureId;
            ActiveDocumentTitle = string.IsNullOrWhiteSpace(displayTitle) ? "مستند موقّع إلكترونياً" : displayTitle;

            if (correspondenceId.HasValue)
            {
                var list = await _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 100 });
                _suppressAutoLoad = true;
                try
                {
                    Correspondences.Clear();
                    foreach (var c in list.Items) Correspondences.Add(c);
                    SelectedCorrespondence = Correspondences.FirstOrDefault(c => c.Id == correspondenceId.Value);
                    SelectedAttachment = null;
                }
                finally
                {
                    _suppressAutoLoad = false;
                }
            }

            var dl = await _api.DownloadStampedSignedPdfAsync(signatureId, "ViewRendered");
            ApplyLoadedDocument(dl, "application/pdf", expectedOriginalSha256: null);
            SuccessMessage = $"تم فتح المستند الموقّع للعرض الآمن ({dl.TraceEventCode ?? "DLP"}) دون حفظه على الجهاز.";
        });
    }

    private async Task LoadCorrespondenceAttachmentsAsync(Guid corrId, bool autoRenderFirst = false, Guid? targetAttachmentId = null)
    {
        try
        {
            var detail = await _api.GetCorrespondenceDetailAsync(corrId);
            _suppressAutoLoad = true;
            try
            {
                Attachments.Clear();
                foreach (var a in detail.Attachments) Attachments.Add(a);
                SelectedAttachment = targetAttachmentId.HasValue
                    ? Attachments.FirstOrDefault(a => a.Id == targetAttachmentId.Value) ?? Attachments.FirstOrDefault()
                    : Attachments.FirstOrDefault();
            }
            finally
            {
                _suppressAutoLoad = false;
            }

            if (autoRenderFirst && SelectedAttachment is not null)
            {
                await LoadAndRenderAttachmentCoreAsync(SelectedAttachment);
            }
        }
        catch
        {
            Attachments.Clear();
        }
    }

    private async Task LoadAndRenderAttachmentAsync(CorrespondenceAttachmentDto att)
    {
        RefreshWatermark();
        await RunSafeAsync(() => LoadAndRenderAttachmentCoreAsync(att));
    }

    private async Task LoadAndRenderAttachmentCoreAsync(CorrespondenceAttachmentDto att)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        _activeSignedSignatureId = null;
        ActiveDocumentTitle = att.OriginalFileName;
        RefreshWatermark();
        var download = await _api.DownloadStampedAttachmentAsync(att.Id, "ViewRendered", ct);
        if (ct.IsCancellationRequested) return;
        ApplyLoadedDocument(download, string.IsNullOrWhiteSpace(att.MimeType) ? download.FileName : att.MimeType, att.Sha256Hash);
    }

    private void ApplyLoadedDocument(AttachmentDownloadResult download, string mimeOrName, string? expectedOriginalSha256)
    {
        var bytes = download.Bytes;
        var actualSha = DocumentRenderHelper.ComputeSha256Hex(bytes);

        var expectedVaultSha = !string.IsNullOrWhiteSpace(download.OriginalSha256)
            ? download.OriginalSha256
            : expectedOriginalSha256;

        if (!string.IsNullOrWhiteSpace(expectedOriginalSha256)
            && !string.IsNullOrWhiteSpace(expectedVaultSha)
            && !string.Equals(expectedVaultSha, expectedOriginalSha256, StringComparison.OrdinalIgnoreCase))
        {
            ClearRenderedState();
            ErrorMessage = "تحذير أمني: بصمة الملف الأصلية لا تطابق المسجل.";
            return;
        }

        if (!string.IsNullOrWhiteSpace(download.DeliveredSha256))
        {
            if (!string.Equals(actualSha, download.DeliveredSha256, StringComparison.OrdinalIgnoreCase))
            {
                ClearRenderedState();
                ErrorMessage = "تحذير: بصمة SHA-256 للنسخة المستلمة لا تطابق توقيع الخادم.";
                return;
            }
        }
        else if (!string.IsNullOrWhiteSpace(expectedOriginalSha256)
                 && !string.Equals(actualSha, expectedOriginalSha256, StringComparison.OrdinalIgnoreCase))
        {
            ClearRenderedState();
            ErrorMessage = "تحذير: بصمة SHA-256 للمستند لا تطابق البصمة المخزنة.";
            return;
        }

        _currentFileBytes = bytes;
        _currentMimeOrName = mimeOrName;

        var code = !string.IsNullOrWhiteSpace(download.ForensicTraceCode)
            ? download.ForensicTraceCode
            : _session.CurrentUser?.ForensicTraceCode ?? "TR-SYS0-0";
        var evt = string.IsNullOrWhiteSpace(download.TraceEventCode) ? "محلي" : download.TraceEventCode;
        VerifiedSha256Display = $"سلامة الملف: مطابق ✓ | بصمة النسخة: {code} · {evt} | SHA-256: {actualSha[..Math.Min(16, actualSha.Length)]}...";

        if (!string.IsNullOrWhiteSpace(download.TraceEventCode))
        {
            var user = _session.CurrentUser?.FullNameAr ?? _session.CurrentUser?.Username;
            WatermarkText = _watermarkMode == "TraceCodeAndName" && !string.IsNullOrWhiteSpace(user)
                ? $"REF:{code} · {user} · {_session.ServerHijriDate} · {evt}"
                : $"REF:{code} · {_session.ServerHijriDate} · {evt}";
        }

        var isPdfMagic = bytes.Length >= 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F';
        TotalPages = (_currentMimeOrName.Contains("pdf", StringComparison.OrdinalIgnoreCase) || isPdfMagic)
            ? DocumentRenderHelper.GetPdfPageCount(bytes)
            : 1;
        CurrentPage = 1;
        RotationAngle = 0;
        ZoomScale = 1.0;
        RenderCurrentPage();
    }

    private void ClearRenderedState()
    {
        _currentFileBytes = null;
        RenderedPageImage = null;
        TotalPages = 1;
        CurrentPage = 1;
        VerifiedSha256Display = "—";
        OnPropertyChanged(nameof(PageCounterDisplay));
    }

    private void RenderCurrentPage()
    {
        if (_currentFileBytes is null) return;
        RenderedPageImage = DocumentRenderHelper.RenderDocumentPage(_currentFileBytes, _currentMimeOrName, CurrentPage - 1, dpi: 150);
        OnPropertyChanged(nameof(PageCounterDisplay));
    }

    [RelayCommand]
    private void NextPage()
    {
        if (CurrentPage >= TotalPages) return;
        CurrentPage++;
        RenderCurrentPage();
    }

    [RelayCommand]
    private void PrevPage()
    {
        if (CurrentPage <= 1) return;
        CurrentPage--;
        RenderCurrentPage();
    }

    [RelayCommand]
    private void ZoomIn() => ZoomScale = Math.Min(2.5, Math.Round(ZoomScale + 0.15, 2));

    [RelayCommand]
    private void ZoomOut() => ZoomScale = Math.Max(0.4, Math.Round(ZoomScale - 0.15, 2));

    [RelayCommand]
    private void ResetZoom() => ZoomScale = 1.0;

    [RelayCommand]
    private void Rotate90() => RotationAngle = (RotationAngle + 90) % 360;

    [RelayCommand]
    private async Task PrintCurrentAsync()
    {
        if (!CanPrint)
        {
            ErrorMessage = "لا تملك صلاحية طباعة المستندات من داخل العارض.";
            return;
        }

        if (_activeSignedSignatureId is null && SelectedAttachment is null) return;
        await RunSafeAsync(async () =>
        {
            AttachmentDownloadResult stamped;
            string title;
            string mimeOrName;

            if (_activeSignedSignatureId.HasValue)
            {
                stamped = await _api.DownloadStampedSignedPdfAsync(_activeSignedSignatureId.Value, "PrintStamped");
                title = ActiveDocumentTitle ?? "مستند موقّع إلكترونياً";
                mimeOrName = "application/pdf";
            }
            else
            {
                stamped = await _api.DownloadStampedAttachmentAsync(SelectedAttachment!.Id, "PrintStamped");
                title = SelectedAttachment.OriginalFileName;
                mimeOrName = string.IsNullOrWhiteSpace(SelectedAttachment.MimeType) ? stamped.FileName : SelectedAttachment.MimeType;
            }

            if (DocumentRenderHelper.PrintDocument(stamped.Bytes, mimeOrName, title))
            {
                SuccessMessage = $"تمت الطباعة الموثّقة بالعلامة المائية وتسجيلها أمنياً ({stamped.TraceEventCode ?? "DLP"}).";
            }
        });
    }

    private async Task RefreshDlpPolicyAsync()
    {
        try
        {
            var policy = await _api.GetDlpPolicyAsync();
            if (policy is not null)
            {
                _watermarkMode = policy.WatermarkMode;
                WatermarkOpacity = Math.Clamp(policy.GridTileOpacity + 0.04, 0.08, 0.28);
            }
        }
        catch
        {
            // Keep defaults offline/test-time
        }
    }

    private void RefreshWatermark()
    {
        var code = string.IsNullOrWhiteSpace(_session.CurrentUser?.ForensicTraceCode)
            ? "TR-SYS0-0"
            : _session.CurrentUser!.ForensicTraceCode;
        var user = _session.CurrentUser?.FullNameAr ?? _session.CurrentUser?.Username ?? "مستخدم تراسل";
        WatermarkText = _watermarkMode == "TraceCodeAndName"
            ? $"REF:{code} · {user} · {_session.ServerHijriDate} هـ"
            : $"REF:{code} · {_session.ServerHijriDate} هـ · {_session.CurrentServerLocalTime:HH:mm}";
    }
}
