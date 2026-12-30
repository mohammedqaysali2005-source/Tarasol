using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-05 / SCR-08 / SCR-11 / SCR-15 Server-paged Correspondence Register ViewModel.
/// </summary>
public sealed partial class CorrespondenceListViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private string _screenTitle = "سجل المراسلات الإدارية";

    [ObservableProperty]
    private string _screenSubtitle = "استعراض، تصفية، وتصدير المراسلات وفق نطاق الصلاحية RLS";

    [ObservableProperty]
    private CorrespondenceDirection? _fixedDirection;

    [ObservableProperty]
    private string? _searchText;

    [ObservableProperty]
    private CorrespondenceStatus? _selectedStatus;

    [ObservableProperty]
    private PriorityLevel? _selectedPriority;

    [ObservableProperty]
    private SecrecyLevel? _selectedSecrecy;

    [ObservableProperty]
    private Guid? _selectedDepartmentId;

    [ObservableProperty]
    private short? _selectedHijriYear;

    [ObservableProperty]
    private bool _overdueOnly;

    [ObservableProperty]
    private bool _unreadOnly;

    [ObservableProperty]
    private bool _needsReplyOnly;

    [ObservableProperty]
    private bool _showExtraFilters;

    [ObservableProperty]
    private bool _isDenseMode;

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _pageSize = 20;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _totalPages = 1;

    [ObservableProperty]
    private bool _hasPreviousPage;

    [ObservableProperty]
    private bool _hasNextPage;

    [ObservableProperty]
    private CorrespondenceListItemDto? _selectedItem;

    public ObservableCollection<CorrespondenceListItemDto> Items { get; } = [];
    public ObservableCollection<DepartmentDto> Departments { get; } = [];

    public int[] PageSizeOptions { get; } = [10, 20, 50];

    public CorrespondenceListViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public bool CanCreate => _session.HasPermission("Correspondence.Create");
    public bool CanExport => _session.HasPermission("Reports.Export");

    public event EventHandler<Guid>? OpenDetailRequested;
    public event EventHandler<CorrespondenceDirection>? CreateRequested;

    public async Task ConfigureAndLoadAsync(CorrespondenceDirection? direction, bool overdueOnly = false)
    {
        FixedDirection = direction;
        OverdueOnly = overdueOnly;
        CurrentPage = 1;

        (ScreenTitle, ScreenSubtitle) = (direction, overdueOnly) switch
        {
            (_, true) => ("متابعة المتأخرات ومؤشرات SLA", "المراسلات المتأخرة عن المهل المعتمدة بأيام العمل الرسمية"),
            (CorrespondenceDirection.Inbound, _) => ("سجل الوارد الإداري", "كافة المراسلات والخطابات الواردة للجهة وإداراتها"),
            (CorrespondenceDirection.Outbound, _) => ("سجل الصادر الإداري", "المراسلات الصادرة للجهات الخارجية ومتابعة التسليم"),
            (CorrespondenceDirection.Internal, _) => ("سجل المراسلات والمذكرات الداخلية", "التخاطب الداخلي بين إدارات وأقسام الجهة"),
            _ => ("البحث والاستعراض الموحد للمراسلات", "كافة المراسلات المصرح بها ضمن نطاق الصلاحيات")
        };

        if (Departments.Count == 0)
        {
            try
            {
                var deps = await _api.GetDepartmentsAsync();
                Departments.Clear();
                foreach (var d in deps) Departments.Add(d);
            }
            catch
            {
                // Directory load failure shouldn't block table load
            }
        }

        await LoadPageAsync();
    }

    [RelayCommand]
    public async Task LoadPageAsync()
    {
        await RunSafeAsync(async () =>
        {
            var filter = new CorrespondenceQueryFilter
            {
                Direction = FixedDirection,
                Status = SelectedStatus,
                Priority = SelectedPriority,
                SecrecyLevel = SelectedSecrecy,
                DepartmentId = SelectedDepartmentId,
                HijriYear = SelectedHijriYear,
                Search = SearchText,
                OverdueOnly = OverdueOnly ? true : null,
                UnreadOnly = UnreadOnly ? true : null,
                NeedsReplyOnly = NeedsReplyOnly ? true : null,
                Page = CurrentPage,
                PageSize = PageSize
            };

            var result = await _api.GetCorrespondencesAsync(filter);
            Items.Clear();
            foreach (var item in result.Items)
            {
                Items.Add(item);
            }

            TotalCount = result.TotalCount;
            TotalPages = Math.Max(1, result.TotalPages);
            HasPreviousPage = result.HasPreviousPage;
            HasNextPage = result.HasNextPage;
        });
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        CurrentPage = 1;
        await LoadPageAsync();
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        SearchText = null;
        SelectedStatus = null;
        SelectedPriority = null;
        SelectedSecrecy = null;
        SelectedDepartmentId = null;
        SelectedHijriYear = null;
        UnreadOnly = false;
        NeedsReplyOnly = false;
        OverdueOnly = false;
        CurrentPage = 1;
        await LoadPageAsync();
    }

    [RelayCommand]
    private void ToggleExtraFilters() => ShowExtraFilters = !ShowExtraFilters;

    [RelayCommand]
    private void ToggleDense() => IsDenseMode = !IsDenseMode;

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!HasNextPage) return;
        CurrentPage++;
        await LoadPageAsync();
    }

    [RelayCommand]
    private async Task PrevPageAsync()
    {
        if (!HasPreviousPage || CurrentPage <= 1) return;
        CurrentPage--;
        await LoadPageAsync();
    }

    [RelayCommand]
    private void OpenSelected(CorrespondenceListItemDto? item)
    {
        var target = item ?? SelectedItem;
        if (target is not null)
        {
            OpenDetailRequested?.Invoke(this, target.Id);
        }
    }

    [RelayCommand]
    private void CreateNew()
    {
        CreateRequested?.Invoke(this, FixedDirection ?? CorrespondenceDirection.Inbound);
    }

    [RelayCommand]
    private async Task ExportExcelAsync()
    {
        if (!CanExport)
        {
            ErrorMessage = "لا تملك صلاحية تصدير السجلات.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var filters = new ReportFilterRequestDto
            {
                DirectionType = FixedDirection.HasValue ? (int)FixedDirection.Value : null,
                HijriYear = SelectedHijriYear,
                DepartmentId = SelectedDepartmentId
            };
            var reportCode = FixedDirection switch
            {
                CorrespondenceDirection.Inbound => "RPT-02",
                CorrespondenceDirection.Outbound => "RPT-03",
                CorrespondenceDirection.Internal => "RPT-04",
                _ => "RPT-01"
            };
            var generated = await _api.GenerateReportAsync(reportCode, ReportOutputFormat.Excel, filters);

            var dlg = new SaveFileDialog
            {
                FileName = generated.FileName,
                Filter = "Excel Workbook (*.xlsx)|*.xlsx"
            };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, generated.Content);
                SuccessMessage = $"تم تصدير السجل بنجاح إلى: {dlg.FileName}";
            }
        });
    }
}
