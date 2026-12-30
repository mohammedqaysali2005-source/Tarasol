using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// External Entities Directory, Organization Employees & Shared Lookups ViewModel.
/// </summary>
public sealed partial class DirectoryViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private ExternalEntityDto? _selectedEntity;

    [ObservableProperty]
    private string _editCode = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string _editType = "جهة / مؤسسة";

    [ObservableProperty]
    private string _editGovernorate = "المنطقة الوسطى";

    [ObservableProperty]
    private string? _editPhone;

    [ObservableProperty]
    private string? _editEmail;

    [ObservableProperty]
    private bool _editIsActive = true;

    public ObservableCollection<ExternalEntityDto> ExternalEntities { get; } = [];
    public ObservableCollection<EmployeeDto> Employees { get; } = [];
    public ObservableCollection<LookupItemDto> Lookups { get; } = [];

    public DirectoryViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public bool CanManageDirectory => _session.HasPermission("Directory.Create") || _session.HasPermission("Directory.Edit");

    partial void OnSelectedEntityChanged(ExternalEntityDto? value)
    {
        if (value is null) return;
        EditCode = value.Code;
        EditName = value.NameAr;
        EditType = value.EntityTypeAr;
        EditGovernorate = value.GovernorateAr ?? string.Empty;
        EditPhone = value.Phone;
        EditEmail = value.Email;
        EditIsActive = value.IsActive;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var extTask = _api.GetExternalEntitiesAsync(SearchQuery);
            var empTask = _api.GetEmployeesAsync();
            var lookTask = _api.GetLookupsAsync();
            await Task.WhenAll(extTask, empTask, lookTask);

            ExternalEntities.Clear();
            foreach (var e in extTask.Result) ExternalEntities.Add(e);

            Employees.Clear();
            foreach (var emp in empTask.Result) Employees.Add(emp);

            Lookups.Clear();
            foreach (var l in lookTask.Result) Lookups.Add(l);
        });
    }

    [RelayCommand]
    private void StartNewEntity()
    {
        SelectedEntity = null;
        EditCode = string.Empty;
        EditName = string.Empty;
        EditType = "جهة / مؤسسة";
        EditGovernorate = "المنطقة الشرقية";
        EditPhone = null;
        EditEmail = null;
        EditIsActive = true;
    }

    [RelayCommand]
    private async Task SaveEntityAsync()
    {
        if (string.IsNullOrWhiteSpace(EditName) || (SelectedEntity is null && string.IsNullOrWhiteSpace(EditCode)))
        {
            ErrorMessage = "يرجى إدخال رمز الجهة واسمها الكامل.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            if (SelectedEntity is null)
            {
                await _api.CreateExternalEntityAsync(new CreateExternalEntityRequestDto(
                    EditCode.Trim(), EditName.Trim(), EditType.Trim(), EditGovernorate.Trim(), EditPhone, EditEmail, null));
                SuccessMessage = "تمت إضافة الجهة الخارجية بنجاح.";
            }
            else
            {
                await _api.UpdateExternalEntityAsync(SelectedEntity.Id, new UpdateExternalEntityRequestDto(
                    EditName.Trim(), EditType.Trim(), EditGovernorate.Trim(), EditPhone, EditEmail, null, EditIsActive));
                SuccessMessage = "تم تحديث بيانات الجهة بنجاح.";
            }
            await LoadAsync();
        });
    }
}
