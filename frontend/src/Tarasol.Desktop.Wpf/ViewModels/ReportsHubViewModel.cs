using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-21 Reports Portal (strictly RPT-01..RPT-27; RPT-28 IT governance report blocked from Employee Desktop).
/// </summary>
public sealed partial class ReportsHubViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;
    private List<ReportDefinitionDto> _allEmployeeReports = [];
    private byte[]? _cachedPreviewPdfBytes;

    [ObservableProperty]
    private string _selectedGroup = "الكل";

    [ObservableProperty]
    private ReportDefinitionDto? _selectedReport;

    [ObservableProperty]
    private short? _filterHijriYear;

    [ObservableProperty]
    private Guid? _filterDepartmentId;

    [ObservableProperty]
    private DateTime? _filterFromDate;

    [ObservableProperty]
    private DateTime? _filterToDate;

    [ObservableProperty]
    private BitmapImage? _pdfPreviewPage;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _totalPages = 1;

    [ObservableProperty]
    private double _zoomScale = 1.0;

    public string PreviewWatermarkText
    {
        get
        {
            var code = string.IsNullOrWhiteSpace(_session.CurrentUser?.ForensicTraceCode)
                ? "TR-SYS0-0"
                : _session.CurrentUser!.ForensicTraceCode;
            return $"REF:{code} · {_session.ServerHijriDate} هـ";
        }
    }

    public string PageCounterDisplay => _cachedPreviewPdfBytes is null ? "لا توجد معاينة" : $"الصفحة {CurrentPage} من {TotalPages}";
    public string ZoomDisplay => $"{Math.Round(ZoomScale * 100)}%";

    public ObservableCollection<string> Groups { get; } = ["الكل"];
    public ObservableCollection<ReportDefinitionDto> VisibleReports { get; } = [];
    public ObservableCollection<DepartmentDto> Departments { get; } = [];

    public ReportsHubViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
        _filterHijriYear = session.ActiveHijriYear;
    }

    public bool CanExport => _session.HasPermission("Reports.Export");

    partial void OnSelectedGroupChanged(string value) => ApplyGroupFilter();

    partial void OnSelectedReportChanged(ReportDefinitionDto? value) => InvalidatePreviewCache();
    partial void OnFilterHijriYearChanged(short? value) => InvalidatePreviewCache();
    partial void OnFilterDepartmentIdChanged(Guid? value) => InvalidatePreviewCache();
    partial void OnFilterFromDateChanged(DateTime? value) => InvalidatePreviewCache();
    partial void OnFilterToDateChanged(DateTime? value) => InvalidatePreviewCache();

    private void InvalidatePreviewCache()
    {
        _cachedPreviewPdfBytes = null;
        PdfPreviewPage = null;
        CurrentPage = 1;
        TotalPages = 1;
        OnPropertyChanged(nameof(PageCounterDisplay));
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var defsTask = _api.GetReportDefinitionsAsync();
            var depsTask = _api.GetDepartmentsAsync();
            await Task.WhenAll(defsTask, depsTask);

            // Strictly exclude IT governance RPT-28 from Employee Desktop App
            _allEmployeeReports = defsTask.Result
                .Where(r => !r.RequiresAdminApp && !string.Equals(r.ReportCode, "RPT-28", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.DisplayOrder)
                .ToList();

            Groups.Clear();
            Groups.Add("الكل");
            foreach (var g in _allEmployeeReports.Select(r => r.GroupNameAr).Distinct())
            {
                Groups.Add(g);
            }
            SelectedGroup = "الكل";

            Departments.Clear();
            foreach (var d in depsTask.Result) Departments.Add(d);

            ApplyGroupFilter();
            SelectedReport ??= VisibleReports.FirstOrDefault();
        });
    }

    [RelayCommand]
    private async Task PreviewPdfAsync()
    {
        if (SelectedReport is null || !SelectedReport.SupportsPdf) return;
        await RunSafeAsync(async () =>
        {
            var file = await _api.GenerateReportAsync(SelectedReport.ReportCode, ReportOutputFormat.Pdf, BuildFilter());
            LoadPdfPreviewBytes(file.Content);
            SuccessMessage = $"تمت معاينة التقرير {SelectedReport.ReportCode} ({TotalPages} صفحات).";
        });
    }

    [RelayCommand]
    private void PrevPage()
    {
        if (_cachedPreviewPdfBytes is null || CurrentPage <= 1) return;
        CurrentPage--;
        RenderCurrentPreviewPage();
    }

    [RelayCommand]
    private void NextPage()
    {
        if (_cachedPreviewPdfBytes is null || CurrentPage >= TotalPages) return;
        CurrentPage++;
        RenderCurrentPreviewPage();
    }

    [RelayCommand]
    private void ZoomIn()
    {
        ZoomScale = Math.Min(2.4, Math.Round(ZoomScale + 0.15, 2));
        OnPropertyChanged(nameof(ZoomDisplay));
    }

    [RelayCommand]
    private void ZoomOut()
    {
        ZoomScale = Math.Max(0.5, Math.Round(ZoomScale - 0.15, 2));
        OnPropertyChanged(nameof(ZoomDisplay));
    }

    [RelayCommand]
    private void ResetZoom()
    {
        ZoomScale = 1.0;
        OnPropertyChanged(nameof(ZoomDisplay));
    }

    [RelayCommand]
    private async Task PrintReportAsync()
    {
        if (SelectedReport is null)
        {
            ErrorMessage = "اختر تقريراً أولاً.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            if (_cachedPreviewPdfBytes is null)
            {
                var file = await _api.GenerateReportAsync(SelectedReport.ReportCode, ReportOutputFormat.Pdf, BuildFilter());
                LoadPdfPreviewBytes(file.Content);
            }
            if (_cachedPreviewPdfBytes is not null && DocumentRenderHelper.PrintPdf(_cachedPreviewPdfBytes, SelectedReport.TitleAr))
            {
                SuccessMessage = $"تم إرسال التقرير {SelectedReport.ReportCode} للطباعة بنجاح.";
            }
        });
    }

    private void LoadPdfPreviewBytes(byte[] pdfBytes)
    {
        _cachedPreviewPdfBytes = pdfBytes;
        TotalPages = Math.Max(1, DocumentRenderHelper.GetPdfPageCount(pdfBytes));
        CurrentPage = 1;
        RenderCurrentPreviewPage();
    }

    private void RenderCurrentPreviewPage()
    {
        if (_cachedPreviewPdfBytes is null) return;
        PdfPreviewPage = DocumentRenderHelper.RenderDocumentPage(_cachedPreviewPdfBytes, "application/pdf", CurrentPage - 1, dpi: 135);
        OnPropertyChanged(nameof(PageCounterDisplay));
    }

    [RelayCommand]
    private async Task ExportPdfAsync() => await ExportAsync(ReportOutputFormat.Pdf, "PDF Document (*.pdf)|*.pdf");

    [RelayCommand]
    private async Task ExportExcelAsync() => await ExportAsync(ReportOutputFormat.Excel, "Excel Workbook (*.xlsx)|*.xlsx");

    [RelayCommand]
    private async Task ExportWordAsync() => await ExportAsync(ReportOutputFormat.Word, "Word Document (*.docx)|*.docx");

    private async Task ExportAsync(ReportOutputFormat format, string fileFilter)
    {
        if (SelectedReport is null)
        {
            ErrorMessage = "اختر تقريراً أولاً.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var file = await _api.GenerateReportAsync(SelectedReport.ReportCode, format, BuildFilter());
            if (format == ReportOutputFormat.Pdf)
            {
                LoadPdfPreviewBytes(file.Content);
            }
            var dlg = new SaveFileDialog { FileName = file.FileName, Filter = fileFilter };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, file.Content);
                SuccessMessage = $"تم تصدير {SelectedReport.ReportCode} بنجاح إلى: {dlg.FileName}";
            }
        });
    }

    private ReportFilterRequestDto BuildFilter() => new()
    {
        HijriYear = FilterHijriYear,
        DepartmentId = FilterDepartmentId,
        FromUtc = FilterFromDate?.ToUniversalTime(),
        ToUtc = FilterToDate?.ToUniversalTime()
    };

    private void ApplyGroupFilter()
    {
        VisibleReports.Clear();
        var filtered = string.IsNullOrWhiteSpace(SelectedGroup) || SelectedGroup == "الكل"
            ? _allEmployeeReports
            : _allEmployeeReports.Where(r => r.GroupNameAr == SelectedGroup);
        foreach (var r in filtered) VisibleReports.Add(r);
    }
}
