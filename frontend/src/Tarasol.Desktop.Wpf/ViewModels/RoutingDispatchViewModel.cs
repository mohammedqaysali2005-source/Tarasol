using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed record OrgTreeNode(
    Guid Id,
    string Title,
    string Subtitle,
    Guid DepartmentId,
    Guid? SectionId,
    Guid? EmployeeId,
    ObservableCollection<OrgTreeNode> Children,
    bool HasActiveManager = true,
    bool IsAllowed = true);

public sealed record StagedRoutingTarget(
    Guid DepartmentId,
    string DepartmentNameAr,
    Guid? SectionId,
    string? SectionNameAr,
    Guid? EmployeeId,
    string? EmployeeNameAr,
    bool IsPrimary,
    RoutingActionType ActionType,
    int Workdays,
    string? Instruction);

public sealed record RoutingModeOption(RoutingMode Mode, string TitleAr, string DescriptionAr);

/// <summary>
/// Unified Simple Arabic Referral Modal ViewModel enforcing single-holder modes,
/// eligible targets from Admin Panel rules, missing-manager indicator, and
/// mandatory confirmation + attachment preview before final dispatch (no withdrawal allowed).
/// </summary>
public sealed partial class RoutingDispatchViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private string _treeSearch = string.Empty;

    [ObservableProperty]
    private Guid? _targetCorrespondenceId;

    [ObservableProperty]
    private string _targetRegistryNumber = string.Empty;

    [ObservableProperty]
    private string _targetSubject = string.Empty;

    [ObservableProperty]
    private bool _isSelectedLocked;

    [ObservableProperty]
    private string? _selectedLockReason;

    [ObservableProperty]
    private RoutingMode _selectedMode = RoutingMode.ExclusiveTransfer;

    [ObservableProperty]
    private Guid? _parentRoutingId;

    [ObservableProperty]
    private bool _selectedTargetIsPrimary = true;

    [ObservableProperty]
    private RoutingActionType _selectedActionType = RoutingActionType.Forward;

    [ObservableProperty]
    private int _stepWorkdays = 5;

    [ObservableProperty]
    private string _instructionText = string.Empty;

    [ObservableProperty]
    private OrgTreeNode? _selectedTreeNode;

    [ObservableProperty]
    private bool _isConfirmStepOpen;

    public ObservableCollection<RoutingModeOption> AvailableModes { get; } =
    [
        new(RoutingMode.ExclusiveTransfer, "غير مشتركة (جهة واحدة)", "تنتقل المسؤولية فوراً إلى المستلم وتنتهي مسؤوليتك."),
        new(RoutingMode.SharedNeedsReply, "مشتركة تحتاج رداً", "جهتان أو أكثر معاً — تتوقف مسؤوليتك حتى ترد جميعها ثم تعود إليك."),
        new(RoutingMode.SharedForInfo, "مشتركة للاطلاع", "جهتان أو أكثر معاً — تنتهي مسؤوليتك وتؤرشف كل جهة نسختها."),
        new(RoutingMode.InternalAssignment, "تكليف موظف داخل إدارتك", "يعود رد الموظف إليك داخل الإدارة دون إحالة خارجية.")
    ];

    public ObservableCollection<OrgTreeNode> FilteredTree { get; } = [];
    public ObservableCollection<StagedRoutingTarget> StagedTargets { get; } = [];
    public ObservableCollection<CorrespondenceAttachmentDto> PreviewAttachments { get; } = [];

    private List<DepartmentDto> _departments = [];
    private List<EmployeeDto> _employees = [];
    private List<EligibleDepartmentDto> _eligible = [];

    public RoutingDispatchViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public event EventHandler? CloseRequested;
    public event EventHandler<Guid>? BatchDispatched;

    public bool IsPrimaryCheckboxEnabled => SelectedMode != RoutingMode.SharedForInfo && SelectedActionType != RoutingActionType.CcCopy;
    public bool HasPrimaryTarget => StagedTargets.Any(t => t.IsPrimary && t.ActionType != RoutingActionType.CcCopy);
    public string SelectedModeDescription => AvailableModes.FirstOrDefault(m => m.Mode == SelectedMode)?.DescriptionAr ?? string.Empty;
    public string SelectedModeTitle => AvailableModes.FirstOrDefault(m => m.Mode == SelectedMode)?.TitleAr ?? "إحالة";
    public string TargetHeaderDisplay => string.IsNullOrWhiteSpace(TargetRegistryNumber)
        ? TargetSubject
        : $"{TargetRegistryNumber} — {TargetSubject}";
    public string CalculatedDueDisplay => StepWorkdays is < 1 or > 60
        ? "مدة المهلة يجب أن تكون بين 1 و60 يوم عمل."
        : $"موعد الاستحقاق المتوقع (السبت-الأربعاء): {ClientPolicyHelper.EstimateDueWorkdays(_session.CurrentServerLocalTime.DateTime, StepWorkdays):yyyy/MM/dd}";

    public string ConfirmTargetsSummary => string.Join("، ", StagedTargets.Select(t =>
        !string.IsNullOrWhiteSpace(t.EmployeeNameAr) ? $"{t.EmployeeNameAr} ({t.DepartmentNameAr})"
        : !string.IsNullOrWhiteSpace(t.SectionNameAr) ? $"{t.SectionNameAr} ({t.DepartmentNameAr})"
        : t.DepartmentNameAr));

    partial void OnTreeSearchChanged(string value) => RebuildOrgTree();
    partial void OnStepWorkdaysChanged(int value) => OnPropertyChanged(nameof(CalculatedDueDisplay));
    partial void OnTargetRegistryNumberChanged(string value) => OnPropertyChanged(nameof(TargetHeaderDisplay));
    partial void OnTargetSubjectChanged(string value) => OnPropertyChanged(nameof(TargetHeaderDisplay));

    partial void OnSelectedModeChanged(RoutingMode value)
    {
        StagedTargets.Clear();
        SelectedActionType = value switch
        {
            RoutingMode.SharedForInfo => RoutingActionType.CcCopy,
            RoutingMode.SharedNeedsReply => RoutingActionType.ReferForOpinion,
            RoutingMode.InternalAssignment => RoutingActionType.Reassign,
            _ => RoutingActionType.Forward
        };
        SelectedTargetIsPrimary = value != RoutingMode.SharedForInfo;
        OnPropertyChanged(nameof(IsPrimaryCheckboxEnabled));
        OnPropertyChanged(nameof(HasPrimaryTarget));
        OnPropertyChanged(nameof(SelectedModeDescription));
        OnPropertyChanged(nameof(SelectedModeTitle));
        _ = ReloadEligibilityAsync();
    }

    partial void OnSelectedActionTypeChanged(RoutingActionType value)
    {
        if (value == RoutingActionType.CcCopy) SelectedTargetIsPrimary = false;
        OnPropertyChanged(nameof(IsPrimaryCheckboxEnabled));
    }

    public async Task OpenForCorrespondenceAsync(
        Guid correspondenceId,
        string registryNumber,
        string subject,
        bool isLocked,
        string? lockReason,
        RoutingMode initialMode = RoutingMode.ExclusiveTransfer,
        Guid? parentRoutingId = null)
    {
        ClearMessages();
        IsConfirmStepOpen = false;
        StagedTargets.Clear();
        PreviewAttachments.Clear();
        InstructionText = string.Empty;
        TreeSearch = string.Empty;
        StepWorkdays = 5;
        ParentRoutingId = parentRoutingId;
        SelectedMode = initialMode;

        TargetCorrespondenceId = correspondenceId;
        TargetRegistryNumber = registryNumber;
        TargetSubject = subject;
        IsSelectedLocked = isLocked;
        SelectedLockReason = lockReason;
        OnPropertyChanged(nameof(HasPrimaryTarget));
        OnPropertyChanged(nameof(IsPrimaryCheckboxEnabled));

        await RunSafeAsync(async () =>
        {
            var depTask = _api.GetDepartmentsAsync();
            var empTask = _api.GetEmployeesAsync(inboxEligibleOnly: true);
            var eligTask = _api.GetEligibleTargetsAsync(SelectedMode);
            var detailTask = _api.GetCorrespondenceDetailAsync(correspondenceId);
            await Task.WhenAll(depTask, empTask, eligTask, detailTask);

            _departments = depTask.Result.ToList();
            _employees = empTask.Result.ToList();
            _eligible = eligTask.Result.ToList();
            PreviewAttachments.Clear();
            foreach (var att in detailTask.Result.Attachments) PreviewAttachments.Add(att);
            RebuildOrgTree();
        });
    }

    private async Task ReloadEligibilityAsync()
    {
        if (!TargetCorrespondenceId.HasValue) return;
        try
        {
            _eligible = (await _api.GetEligibleTargetsAsync(SelectedMode)).ToList();
            RebuildOrgTree();
        }
        catch { }
    }

    [RelayCommand]
    private void CloseModal()
    {
        IsConfirmStepOpen = false;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void AddSelectedTreeNodeToBatch()
    {
        if (SelectedTreeNode is null)
        {
            ErrorMessage = "اختر إدارة أو قسماً أو موظفاً من شجرة الجهات.";
            return;
        }
        if (StepWorkdays is < 1 or > 60)
        {
            ErrorMessage = "أيام العمل الممنوحة يجب أن تكون بين 1 و60 يوماً.";
            return;
        }
        if (!SelectedTreeNode.IsAllowed)
        {
            ErrorMessage = "لا تسمح قواعد الإحالة في لوحة التحكم بالإحالة إلى هذه الجهة بهذا النوع.";
            return;
        }
        if (!SelectedTreeNode.EmployeeId.HasValue && !SelectedTreeNode.HasActiveManager)
        {
            ErrorMessage = "لا يوجد مدير معيّن لهذه الإدارة حالياً — اختر موظفاً محدداً أو عيّن مديراً من لوحة التحكم.";
            return;
        }
        if (SelectedMode == RoutingMode.InternalAssignment && !SelectedTreeNode.EmployeeId.HasValue)
        {
            ErrorMessage = "التكليف الداخلي يتطلب اختيار موظف محدد من داخل إدارتك.";
            return;
        }
        if (StagedTargets.Any(t =>
                t.DepartmentId == SelectedTreeNode.DepartmentId &&
                t.SectionId == SelectedTreeNode.SectionId &&
                t.EmployeeId == SelectedTreeNode.EmployeeId))
        {
            ErrorMessage = "تمت إضافة هذه الجهة أو الموظف مسبقاً.";
            return;
        }
        if (SelectedMode is RoutingMode.ExclusiveTransfer or RoutingMode.InternalAssignment && StagedTargets.Count >= 1)
        {
            StagedTargets.Clear();
        }

        ClearMessages();
        var dept = _departments.FirstOrDefault(d => d.Id == SelectedTreeNode.DepartmentId);
        var sec = dept?.Sections.FirstOrDefault(s => s.Id == SelectedTreeNode.SectionId);
        var emp = _employees.FirstOrDefault(e => e.Id == SelectedTreeNode.EmployeeId);
        var isInfo = SelectedMode == RoutingMode.SharedForInfo;

        StagedTargets.Add(new StagedRoutingTarget(
            SelectedTreeNode.DepartmentId,
            dept?.NameAr ?? SelectedTreeNode.Title,
            SelectedTreeNode.SectionId,
            sec?.NameAr,
            SelectedTreeNode.EmployeeId,
            emp?.FullNameAr,
            !isInfo,
            SelectedActionType,
            StepWorkdays,
            string.IsNullOrWhiteSpace(InstructionText) ? "يرجى الاطلاع واتخاذ اللازم" : InstructionText.Trim()));

        OnPropertyChanged(nameof(HasPrimaryTarget));
        OnPropertyChanged(nameof(ConfirmTargetsSummary));
    }

    [RelayCommand]
    private void SelectAllDepartmentsAsCircular()
    {
        if (StepWorkdays is < 1 or > 60)
        {
            ErrorMessage = "أيام العمل الممنوحة يجب أن تكون بين 1 و60 يوماً.";
            return;
        }

        SelectedMode = RoutingMode.SharedForInfo;
        ClearMessages();
        StagedTargets.Clear();
        var note = string.IsNullOrWhiteSpace(InstructionText) ? "تعميم للاطلاع والأرشفة" : InstructionText.Trim();
        foreach (var d in _departments)
        {
            var elig = _eligible.FirstOrDefault(x => x.DepartmentId == d.Id);
            if (elig is { AllowedForMode: false } or { HasActiveManager: false }) continue;
            StagedTargets.Add(new StagedRoutingTarget(
                d.Id, d.NameAr, null, null, null, null,
                false, RoutingActionType.CcCopy, StepWorkdays, note));
        }
        OnPropertyChanged(nameof(HasPrimaryTarget));
        OnPropertyChanged(nameof(ConfirmTargetsSummary));
        SuccessMessage = $"تمت إضافة ({StagedTargets.Count}) إدارة جاهزة للتعميم للاطلاع.";
    }

    [RelayCommand]
    private void RemoveStagedTarget(StagedRoutingTarget? target)
    {
        if (target is null) return;
        StagedTargets.Remove(target);
        OnPropertyChanged(nameof(HasPrimaryTarget));
        OnPropertyChanged(nameof(ConfirmTargetsSummary));
    }

    [RelayCommand]
    private void OpenConfirmStep()
    {
        ClearMessages();
        if (!TargetCorrespondenceId.HasValue || TargetCorrespondenceId.Value == Guid.Empty)
        {
            ErrorMessage = "لم تُحدَّد معاملة للإحالة.";
            return;
        }
        if (StagedTargets.Count == 0)
        {
            ErrorMessage = "أضف وجهة واحدة على الأقل إلى قائمة الإحالة.";
            return;
        }
        if (SelectedMode == RoutingMode.ExclusiveTransfer && StagedTargets.Count != 1)
        {
            ErrorMessage = "الإحالة غير المشتركة تقبل جهة واحدة فقط.";
            return;
        }
        if (SelectedMode is RoutingMode.SharedNeedsReply or RoutingMode.SharedForInfo && StagedTargets.Count < 2)
        {
            ErrorMessage = "الإحالة المشتركة تتطلب اختيار جهتين أو أكثر معاً.";
            return;
        }
        OnPropertyChanged(nameof(ConfirmTargetsSummary));
        IsConfirmStepOpen = true;
    }

    [RelayCommand]
    private void CancelConfirmStep() => IsConfirmStepOpen = false;

    [RelayCommand]
    public async Task DispatchBatchAsync()
    {
        if (!TargetCorrespondenceId.HasValue || TargetCorrespondenceId.Value == Guid.Empty) return;
        if (StagedTargets.Count == 0)
        {
            ErrorMessage = "أضف وجهة واحدة على الأقل إلى قائمة الإحالة.";
            return;
        }

        var corrId = TargetCorrespondenceId.Value;
        var ok = await RunSafeAsync(async () =>
        {
            var targets = StagedTargets.Select(t => new RoutingTargetRequestDto(
                t.DepartmentId, t.SectionId, t.EmployeeId, t.IsPrimary, t.ActionType,
                string.IsNullOrWhiteSpace(t.Instruction) ? "يرجى الاطلاع واتخاذ اللازم" : t.Instruction!,
                t.Workdays)).ToList();

            await _api.CreateRoutingBatchAsync(new CreateRoutingBatchRequestDto(
                corrId, targets, SelectedMode, ParentRoutingId));

            IsConfirmStepOpen = false;
            StagedTargets.Clear();
            InstructionText = string.Empty;
            OnPropertyChanged(nameof(HasPrimaryTarget));
            await _api.GetQueueCountsAsync();
        }, "تم تأكيد وإرسال الإحالة بنجاح.");

        if (ok)
        {
            BatchDispatched?.Invoke(this, corrId);
        }
    }

    private void RebuildOrgTree()
    {
        FilteredTree.Clear();
        var q = TreeSearch?.Trim() ?? string.Empty;
        var myDeptId = _session.CurrentUser?.DepartmentId ?? Guid.Empty;

        foreach (var dept in _departments)
        {
            if (SelectedMode == RoutingMode.InternalAssignment && dept.Id != myDeptId) continue;

            var elig = _eligible.FirstOrDefault(x => x.DepartmentId == dept.Id);
            var hasMgr = elig?.HasActiveManager ?? true;
            var isAllowed = elig?.AllowedForMode ?? true;

            var secNodes = new ObservableCollection<OrgTreeNode>();
            foreach (var sec in dept.Sections)
            {
                var empNodes = new ObservableCollection<OrgTreeNode>();
                foreach (var emp in _employees.Where(e => e.DepartmentId == dept.Id && e.SectionId == sec.Id))
                {
                    if (string.IsNullOrWhiteSpace(q) || emp.FullNameAr.Contains(q, StringComparison.OrdinalIgnoreCase))
                    {
                        empNodes.Add(new OrgTreeNode(emp.Id, emp.FullNameAr, emp.JobTitleAr, dept.Id, sec.Id, emp.Id, [], true, isAllowed));
                    }
                }

                if (string.IsNullOrWhiteSpace(q) || sec.NameAr.Contains(q, StringComparison.OrdinalIgnoreCase) || empNodes.Count > 0)
                {
                    secNodes.Add(new OrgTreeNode(sec.Id, sec.NameAr, hasMgr ? "قسم" : "قسم (بلا مدير إدارة)", dept.Id, sec.Id, null, empNodes, hasMgr, isAllowed));
                }
            }

            foreach (var deptEmp in _employees.Where(e => e.DepartmentId == dept.Id && !e.SectionId.HasValue))
            {
                if (string.IsNullOrWhiteSpace(q) || deptEmp.FullNameAr.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    secNodes.Add(new OrgTreeNode(deptEmp.Id, deptEmp.FullNameAr, deptEmp.JobTitleAr, dept.Id, null, deptEmp.Id, [], true, isAllowed));
                }
            }

            if (string.IsNullOrWhiteSpace(q) || dept.NameAr.Contains(q, StringComparison.OrdinalIgnoreCase) || secNodes.Count > 0)
            {
                var sub = !isAllowed ? "غير مسموح بقواعد الإدارة"
                    : !hasMgr ? "بلا مدير معيّن — اختر موظفاً"
                    : !string.IsNullOrWhiteSpace(elig?.ManagerNameAr) ? $"إدارة · المدير: {elig!.ManagerNameAr}"
                    : "إدارة";
                FilteredTree.Add(new OrgTreeNode(dept.Id, dept.NameAr, sub, dept.Id, null, null, secNodes, hasMgr, isAllowed));
            }
        }
    }
}
