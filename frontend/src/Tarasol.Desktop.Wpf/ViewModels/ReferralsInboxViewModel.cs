using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed record OpenRoutingModalArgs(
    Guid CorrespondenceId,
    string RegistryNumber,
    string Subject,
    bool IsRoutingLocked,
    string? LockReason,
    RoutingMode Mode = RoutingMode.ExclusiveTransfer,
    Guid? ParentRoutingId = null);

/// <summary>
/// SCR-12 Four-Tab Unified Referrals Inbox (AssignedToMe, AssignedByMe, AwaitingMyReply, AwaitingOthers).
/// </summary>
public sealed partial class ReferralsInboxViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private string _activeQueue = "AssignedToMe";

    [ObservableProperty]
    private bool _unreadOnly;

    [ObservableProperty]
    private bool _overdueOnly;

    [ObservableProperty]
    private QueueCountsDto _counts = new(0, 0, 0, 0, 0, 0);

    [ObservableProperty]
    private CorrespondenceListItemDto? _selectedItem;

    [ObservableProperty]
    private bool _isCompleteModalOpen;

    [ObservableProperty]
    private string _completionNoteText = string.Empty;

    private Guid? _pendingCompleteRoutingId;

    public ObservableCollection<CorrespondenceListItemDto> Items { get; } = [];

    public ReferralsInboxViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public bool ShowReceiveCompleteActions => ActiveQueue is "AssignedToMe" or "AwaitingMyReply";

    partial void OnActiveQueueChanged(string value) => OnPropertyChanged(nameof(ShowReceiveCompleteActions));

    public event EventHandler<Guid>? OpenCardRequested;
    public event EventHandler<Guid>? OpenTimelineRequested;
    public event EventHandler<OpenRoutingModalArgs>? OpenRoutingDispatchRequested;

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var countsTask = _api.GetQueueCountsAsync();
            var listTask = _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter
            {
                Queue = ActiveQueue,
                UnreadOnly = UnreadOnly ? true : null,
                OverdueOnly = OverdueOnly ? true : null,
                Page = 1,
                PageSize = 50
            });
            await Task.WhenAll(countsTask, listTask);

            Counts = countsTask.Result;
            Items.Clear();
            foreach (var item in listTask.Result.Items)
            {
                Items.Add(item);
            }
        });
    }

    [RelayCommand]
    private async Task SwitchQueueAsync(string queueName)
    {
        ActiveQueue = queueName;
        await LoadAsync();
    }

    private bool IsTargetedToMe(CorrespondenceRoutingDto r, bool isDelegatedItem)
    {
        if (isDelegatedItem) return true;
        var empId = _session.CurrentUser?.EmployeeId ?? Guid.Empty;
        var deptId = _session.CurrentUser?.DepartmentId ?? Guid.Empty;
        var secId = _session.CurrentUser?.SectionId ?? Guid.Empty;

        if (r.ToEmployeeId.HasValue)
            return empId != Guid.Empty && r.ToEmployeeId.Value == empId;
        if (r.ToSectionId.HasValue)
            return r.ToDepartmentId == deptId && r.ToSectionId.Value == secId;
        return r.ToDepartmentId == deptId;
    }

    [RelayCommand]
    private async Task AcknowledgeAsync(CorrespondenceListItemDto? item)
    {
        if (item is null) return;
        await RunSafeAsync(async () =>
        {
            var detail = await _api.GetCorrespondenceDetailAsync(item.Id);
            var routing = detail.Routings.FirstOrDefault(r => r.Status == RoutingStatus.PendingReceipt && IsTargetedToMe(r, item.IsDelegatedToMe));
            if (routing is null)
            {
                ErrorMessage = "لا توجد إحالة موجهة إليك بانتظار تأكيد الاستلام على هذه المعاملة.";
                return;
            }
            await _api.ReceiveRoutingAsync(routing.Id);
            await LoadAsync();
        }, "تم تأكيد استلام الإحالة.");
    }

    [RelayCommand]
    private async Task CompleteRoutingAsync(CorrespondenceListItemDto? item)
    {
        if (item is null) return;
        await RunSafeAsync(async () =>
        {
            var detail = await _api.GetCorrespondenceDetailAsync(item.Id);
            var routing = detail.Routings.FirstOrDefault(r =>
                r.IsPrimary &&
                r.ActionType != RoutingActionType.CcCopy &&
                r.Status is RoutingStatus.PendingReceipt or RoutingStatus.Received or RoutingStatus.InProgress or RoutingStatus.Escalated &&
                IsTargetedToMe(r, item.IsDelegatedToMe));
            if (routing is null)
            {
                ErrorMessage = "لا توجد إحالة تنفيذية موجهة إليك قابلة للإنجاز (نسخ العلم للاطلاع فقط).";
                return;
            }
            _pendingCompleteRoutingId = routing.Id;
            CompletionNoteText = string.Empty;
            IsCompleteModalOpen = true;
        });
    }

    [RelayCommand]
    private async Task ConfirmCompleteRoutingAsync()
    {
        if (!_pendingCompleteRoutingId.HasValue) return;
        var note = string.IsNullOrWhiteSpace(CompletionNoteText) ? "تمت المراجعة وإنجاز المطلوب." : CompletionNoteText.Trim();
        var routingId = _pendingCompleteRoutingId.Value;
        var ok = await RunSafeAsync(async () =>
        {
            await _api.CompleteRoutingAsync(routingId, note);
            IsCompleteModalOpen = false;
            _pendingCompleteRoutingId = null;
            CompletionNoteText = string.Empty;
            await LoadAsync();
        }, "تم تسجيل الرد وإنجاز الإحالة.");

        if (!ok)
        {
            IsCompleteModalOpen = false;
        }
    }

    [RelayCommand]
    private void CancelCompleteRouting()
    {
        IsCompleteModalOpen = false;
        _pendingCompleteRoutingId = null;
        CompletionNoteText = string.Empty;
    }

    [RelayCommand]
    private void OpenCard(CorrespondenceListItemDto? item)
    {
        var target = item ?? SelectedItem;
        if (target is not null) OpenCardRequested?.Invoke(this, target.Id);
    }

    [RelayCommand]
    private void OpenTimeline(CorrespondenceListItemDto? item)
    {
        var target = item ?? SelectedItem;
        if (target is not null) OpenTimelineRequested?.Invoke(this, target.Id);
    }

    [RelayCommand]
    private void ForwardViaTree(CorrespondenceListItemDto? item)
    {
        var target = item ?? SelectedItem;
        if (target is not null)
        {
            OpenRoutingDispatchRequested?.Invoke(this, new OpenRoutingModalArgs(
                target.Id, target.RegistryNumber, target.Subject, target.IsRoutingLocked, target.LockReason));
        }
    }
}
