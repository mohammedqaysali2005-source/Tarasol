using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-10 Official Letter Editor & Live Amiri Letterhead A4 Preview ViewModel (RPT-24).
/// </summary>
public sealed partial class LetterEditorViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;
    private readonly IBrandingService? _branding;
    private bool _suppressDirty;

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private LetterTemplateDto? _selectedTemplate;

    [ObservableProperty]
    private CorrespondenceListItemDto? _linkedCorrespondence;

    [ObservableProperty]
    private string _recipientLine = "الأخوة / الجهة المحترمون";

    [ObservableProperty]
    private string _letterSubject = "خطاب رسمي";

    [ObservableProperty]
    private string _letterBody = "تحية طيبة وبعد،،،\n\nبالإشارة إلى الموضوع أعلاه...";

    [ObservableProperty]
    private string _signatureFooter = "مدير عام الجهة / الإدارة المختصة";

    [ObservableProperty]
    private bool _isHeaderCustomizerExpanded;

    [ObservableProperty]
    private string _customRightHeader = string.Empty;

    [ObservableProperty]
    private string _customLeftHeader = string.Empty;

    [ObservableProperty]
    private string _customFooterText = string.Empty;

    [ObservableProperty]
    private string _previewMinistryLineAr = string.Empty;

    [ObservableProperty]
    private string _previewCountryEn = string.Empty;

    [ObservableProperty]
    private string _previewMinistryEn = string.Empty;

    [ObservableProperty]
    private string _previewAuthorityEn = string.Empty;

    [ObservableProperty]
    private double _previewWatermarkOpacity = 0.05d;

    [ObservableProperty]
    private bool _showWatermarkLogo = true;

    [ObservableProperty]
    private bool _showQrAndBarcode = true;

    [ObservableProperty]
    private bool _cleanOfficialDelivery;

    [ObservableProperty]
    private bool _showEmblemInLetterhead = true;

    [ObservableProperty]
    private bool _showDividerLine = true;

    [ObservableProperty]
    private ImageSource? _customLogoSource;

    [ObservableProperty]
    private bool _isSignModalOpen;

    [ObservableProperty]
    private string _signingPinInput = string.Empty;

    [ObservableProperty]
    private bool _includeOfficialStamp = true;

    [ObservableProperty]
    private MySignatureProfileDto? _mySignatureProfile;

    [ObservableProperty]
    private AvailableDelegationDto? _selectedDelegation;

    public ObservableCollection<LetterTemplateDto> Templates { get; } = [];
    public ObservableCollection<CorrespondenceListItemDto> RecentCorrespondences { get; } = [];
    public ObservableCollection<AvailableDelegationDto> AvailableDelegations { get; } = [];

    public event EventHandler<(Guid SignatureId, string Title, Guid? CorrespondenceId)>? OpenSignedPdfInViewerRequested;

    public LetterEditorViewModel(ITarasolApiClient api, ISessionContext session, IBrandingService? branding = null)
    {
        _api = api;
        _session = session;
        _branding = branding;
        ApplyBrandingSnapshot();
    }

    public string PreviewRegistryNumber => LinkedCorrespondence?.RegistryNumber ?? $"{_session.ActiveHijriYear}/مسودة-خطاب";
    public string PreviewHijriDate => $"{_session.ServerHijriDate} هـ";
    public string PreviewGregorianDate => _session.CurrentServerLocalTime.ToString("yyyy/MM/dd");
    public string BrandingSubtitleAr => $"معاينة فورية بترويسة {_branding?.Current.AuthorityNameAr ?? "الجهة"} والخط الأميري الرسمي";

    public string PreviewRightLine1 => SplitHeaderLine(0);
    public string PreviewRightLine2 => SplitHeaderLine(1);
    public string PreviewRightLine3 => SplitHeaderLine(2);

    public string PreviewLeftRendered => CustomLeftHeader
        .Replace("{{RegistryNumber}}", PreviewRegistryNumber, StringComparison.OrdinalIgnoreCase)
        .Replace("{{HijriDate}}", PreviewHijriDate, StringComparison.OrdinalIgnoreCase)
        .Replace("{{GregorianDate}}", $"{PreviewGregorianDate} م", StringComparison.OrdinalIgnoreCase);

    partial void OnCustomRightHeaderChanged(string value)
    {
        OnPropertyChanged(nameof(PreviewRightLine1));
        OnPropertyChanged(nameof(PreviewRightLine2));
        OnPropertyChanged(nameof(PreviewRightLine3));
    }

    partial void OnCustomLeftHeaderChanged(string value) => OnPropertyChanged(nameof(PreviewLeftRendered));

    partial void OnRecipientLineChanged(string value) { if (!_suppressDirty) HasUnsavedChanges = true; }
    partial void OnLetterSubjectChanged(string value) { if (!_suppressDirty) HasUnsavedChanges = true; }
    partial void OnLetterBodyChanged(string value) { if (!_suppressDirty) HasUnsavedChanges = true; }
    partial void OnSignatureFooterChanged(string value) { if (!_suppressDirty) HasUnsavedChanges = true; }

    partial void OnSelectedTemplateChanged(LetterTemplateDto? value)
    {
        if (value is null) return;
        _suppressDirty = true;
        try
        {
            LetterBody = InterpolatePlaceholders(value.BodyTemplate);
            var tplFooter = !string.IsNullOrWhiteSpace(value.DefaultFooterText) ? value.DefaultFooterText : value.FooterText;
            if (!string.IsNullOrWhiteSpace(tplFooter))
            {
                SignatureFooter = tplFooter;
            }
            ShowQrAndBarcode = value.ShowBarcodeByDefault;
            HasUnsavedChanges = false;
        }
        finally { _suppressDirty = false; }
    }

    partial void OnLinkedCorrespondenceChanged(CorrespondenceListItemDto? value)
    {
        OnPropertyChanged(nameof(PreviewRegistryNumber));
        OnPropertyChanged(nameof(PreviewLeftRendered));
        if (value is not null)
        {
            LetterSubject = value.Subject;
            if (!string.IsNullOrWhiteSpace(value.ExternalEntityNameAr))
            {
                RecipientLine = $"الأخوة / {value.ExternalEntityNameAr} المحترمون";
            }
            if (SelectedTemplate is not null)
            {
                LetterBody = InterpolatePlaceholders(SelectedTemplate.BodyTemplate);
            }
        }
    }

    private void ApplyBrandingSnapshot()
    {
        if (_branding is null) return;
        var b = _branding.Current;
        var lines = new[] { b.CountryHeaderLine1, b.AuthorityNameAr, b.SubUnitHeaderAr }
            .Where(s => !string.IsNullOrWhiteSpace(s));
        CustomRightHeader = string.Join("\n", lines);
        PreviewMinistryLineAr = b.MinistryHeaderLineAr;
        PreviewCountryEn = b.CountryHeaderEn;
        PreviewMinistryEn = b.MinistryHeaderEn;
        PreviewAuthorityEn = b.AuthorityNameEn;
        PreviewWatermarkOpacity = b.WatermarkLogoOpacity;
        ShowWatermarkLogo = b.ShowWatermarkLogo;
        CustomLeftHeader = b.LeftHeaderTemplateAr;
        CustomFooterText = string.Join(" | ", new[] { b.FooterAddressLineAr, b.FooterContactLineAr }.Where(s => !string.IsNullOrWhiteSpace(s)));
        ShowEmblemInLetterhead = b.ShowEmblemInLetterhead;
        ShowDividerLine = b.ShowDividerLine;
        CustomLogoSource = _branding.CustomLogoImage;
        if (string.IsNullOrWhiteSpace(SignatureFooter) || SignatureFooter.Contains("الجهة"))
        {
            SignatureFooter = b.AuthorityNameAr;
        }
        OnPropertyChanged(nameof(BrandingSubtitleAr));
    }

    private string SplitHeaderLine(int index)
    {
        var lines = CustomRightHeader.Replace("\r\n", "\n").Split('\n', StringSplitOptions.TrimEntries);
        return index >= 0 && index < lines.Length ? lines[index] : string.Empty;
    }

    private string InterpolatePlaceholders(string template) =>
        template
            .Replace("{{RegistryNumber}}", PreviewRegistryNumber, StringComparison.OrdinalIgnoreCase)
            .Replace("{{RecipientTitle}}", RecipientLine, StringComparison.OrdinalIgnoreCase)
            .Replace("{{HijriDate}}", _session.ServerHijriDate, StringComparison.OrdinalIgnoreCase)
            .Replace("{{GregorianDate}}", PreviewGregorianDate, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Subject}}", LetterSubject, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Department}}", LinkedCorrespondence?.OwnerDepartmentNameAr ?? SplitHeaderLine(2), StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            if (_branding is not null)
            {
                await _branding.RefreshAsync();
                ApplyBrandingSnapshot();
            }

            var tplTask = _api.GetLetterTemplatesAsync();
            var corrTask = _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 25 });
            await Task.WhenAll(tplTask, corrTask);

            Templates.Clear();
            foreach (var t in tplTask.Result) Templates.Add(t);
            SelectedTemplate = Templates.FirstOrDefault();

            RecentCorrespondences.Clear();
            foreach (var c in corrTask.Result.Items) RecentCorrespondences.Add(c);

            await RefreshSignatureProfileCoreAsync();
        });
    }

    private async Task RefreshSignatureProfileCoreAsync()
    {
        try
        {
            var sig = await _api.GetMySignatureProfileAsync();
            MySignatureProfile = sig;
            AvailableDelegations.Clear();
            foreach (var d in sig.ActiveDelegations)
            {
                AvailableDelegations.Add(d);
            }
        }
        catch
        {
            MySignatureProfile = null;
        }
    }

    [RelayCommand]
    private void ToggleHeaderCustomizer() => IsHeaderCustomizerExpanded = !IsHeaderCustomizerExpanded;

    [RelayCommand]
    private async Task ExportPdfAsync() => await ExportDocumentAsync(ReportOutputFormat.Pdf, "PDF Document (*.pdf)|*.pdf");

    [RelayCommand]
    private async Task ExportWordAsync() => await ExportDocumentAsync(ReportOutputFormat.Word, "Word Document (*.docx)|*.docx");

    [RelayCommand]
    private async Task PrintLetterAsync()
    {
        await RunSafeAsync(async () =>
        {
            var file = await _api.GenerateReportAsync("RPT-24", ReportOutputFormat.Pdf, BuildFilterRequest());
            var printed = DocumentRenderHelper.PrintPdf(file.Content, $"خطاب رسمي - {LetterSubject}");
            if (printed)
            {
                SuccessMessage = "تم إرسال الخطاب الرسمي للطباعة المباشرة بنجاح.";
            }
        });
    }

    [RelayCommand]
    private async Task SaveAsAttachmentAsync()
    {
        if (LinkedCorrespondence is null)
        {
            ErrorMessage = "يرجى ربط الخطاب بمعاملة قائمة أولاً لحفظه كمرفق أساسي داخل الخزنة.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var file = await _api.GenerateReportAsync("RPT-24", ReportOutputFormat.Pdf, BuildFilterRequest());
            var tmpPath = Path.Combine(Path.GetTempPath(), $"tarasol-letter-{Guid.NewGuid():N}.pdf");
            try
            {
                await File.WriteAllBytesAsync(tmpPath, file.Content);
                var pages = Math.Max(1, DocumentRenderHelper.GetPdfPageCount(file.Content));
                var uploaded = await _api.UploadAttachmentAsync(
                    LinkedCorrespondence.Id,
                    tmpPath,
                    AttachmentScanMode.DigitalUpload,
                    pages,
                    isPrimary: true);
                SuccessMessage = $"تم حفظ الخطاب كمرفق رسمي بالمعاملة ({LinkedCorrespondence.RegistryNumber}) وتشفيره في الخزنة ({uploaded.OriginalFileName}).";
                HasUnsavedChanges = false;
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        });
    }

    [RelayCommand]
    private async Task RequestDigitalSignatureAsync()
    {
        ErrorMessage = null;
        SuccessMessage = null;
        SigningPinInput = string.Empty;
        SelectedDelegation = null;
        await RunSafeAsync(async () =>
        {
            await RefreshSignatureProfileCoreAsync();
            IsSignModalOpen = true;
        });
    }

    [RelayCommand]
    private void ClearDelegationSelection() => SelectedDelegation = null;

    [RelayCommand]
    private void CancelDigitalSignature()
    {
        IsSignModalOpen = false;
        SigningPinInput = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmDigitalSignatureAsync()
    {
        if (string.IsNullOrWhiteSpace(SigningPinInput))
        {
            ErrorMessage = "يرجى إدخال رمز التوقيع الشخصي (PIN).";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var req = new SignLetterRequestDto(
                LinkedCorrespondence?.Id,
                SelectedTemplate?.Id,
                RecipientLine,
                LetterSubject,
                LetterBody,
                SignatureFooter,
                CustomRightHeader,
                CustomLeftHeader,
                CustomFooterText,
                SigningPinInput.Trim(),
                SelectedDelegation?.DelegatorUserId,
                IncludeOfficialStamp);

            var signed = await _api.SignLetterAsync(req);
            IsSignModalOpen = false;
            SigningPinInput = string.Empty;
            HasUnsavedChanges = false;

            var title = $"خطاب موقّع — {(LinkedCorrespondence?.RegistryNumber ?? LetterSubject)}";
            SuccessMessage = $"{signed.MessageAr} (الرقم التسلسلي: {signed.CertificateSerial}) — تم فتحه للعرض والطباعة داخل التطبيق.";
            OpenSignedPdfInViewerRequested?.Invoke(this, (signed.SignatureId, title, LinkedCorrespondence?.Id));
        });
    }

    public ReportFilterRequestDto BuildFilterRequest() => new()
    {
        CorrespondenceId = LinkedCorrespondence?.Id,
        LetterTemplateId = SelectedTemplate?.Id,
        RecipientTitleAr = RecipientLine,
        LetterSubjectAr = LetterSubject,
        LetterBody = LetterBody,
        SignatureFooterAr = SignatureFooter,
        CustomRightHeader = CustomRightHeader,
        CustomLeftHeader = CustomLeftHeader,
        CustomFooterText = CustomFooterText,
        ShowQrAndBarcode = ShowQrAndBarcode,
        CleanOfficialDelivery = CleanOfficialDelivery,
        HijriYear = _session.ActiveHijriYear
    };

    private async Task ExportDocumentAsync(ReportOutputFormat format, string filter)
    {
        await RunSafeAsync(async () =>
        {
            var file = await _api.GenerateReportAsync("RPT-24", format, BuildFilterRequest());
            var dlg = new SaveFileDialog { FileName = file.FileName, Filter = filter };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, file.Content);
                SuccessMessage = $"تم إصدار الخطاب الرسمي بنجاح: {dlg.FileName}";
            }
        });
    }
}
