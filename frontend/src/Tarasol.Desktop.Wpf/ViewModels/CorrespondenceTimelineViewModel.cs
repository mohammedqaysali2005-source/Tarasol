using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed partial class CorrespondenceTimelineViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;

    [ObservableProperty]
    private Guid _correspondenceId;

    [ObservableProperty]
    private CorrespondenceTimelineDto? _timeline;

    [ObservableProperty]
    private bool _isReplyModalOpen;

    [ObservableProperty]
    private string _replyText = string.Empty;

    [ObservableProperty]
    private bool _isReturnModalOpen;

    [ObservableProperty]
    private string _returnReason = string.Empty;

    public ObservableCollection<TimelineStepDto> Steps { get; } = [];

    public CorrespondenceTimelineViewModel(ITarasolApiClient api)
    {
        _api = api;
    }

    public event EventHandler? CloseRequested;
    public event EventHandler<OpenRoutingModalArgs>? OpenRoutingRequested;

    public bool HasActiveRouting => Timeline?.ActiveCallerRoutingId.HasValue == true;

    public async Task LoadAsync(Guid correspondenceId)
    {
        CorrespondenceId = correspondenceId;
        ClearMessages();
        await RunSafeAsync(async () =>
        {
            var data = await _api.GetCorrespondenceTimelineAsync(correspondenceId);
            Timeline = data;
            Steps.Clear();
            foreach (var s in data.Steps) Steps.Add(s);
            OnPropertyChanged(nameof(HasActiveRouting));
        });
    }

    [RelayCommand]
    private Task RefreshAsync() => CorrespondenceId != Guid.Empty ? LoadAsync(CorrespondenceId) : Task.CompletedTask;

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private async Task ReceiveActiveAsync()
    {
        if (Timeline?.ActiveCallerRoutingId is not Guid rid) return;
        await RunSafeAsync(async () =>
        {
            await _api.ReceiveRoutingAsync(rid);
            await LoadAsync(CorrespondenceId);
        }, "تم تأكيد الاستلام.");
    }

    [RelayCommand]
    private void OpenReplyModal()
    {
        ReplyText = string.Empty;
        IsReplyModalOpen = true;
    }

    [RelayCommand]
    private void CancelReply() => IsReplyModalOpen = false;

    [RelayCommand]
    private async Task SubmitReplyAsync()
    {
        if (Timeline?.ActiveCallerRoutingId is not Guid rid) return;
        if (string.IsNullOrWhiteSpace(ReplyText))
        {
            ErrorMessage = "يرجى كتابة نص الرد أولاً.";
            return;
        }
        await RunSafeAsync(async () =>
        {
            await _api.ReplyRoutingAsync(rid, ReplyText.Trim());
            IsReplyModalOpen = false;
            ReplyText = string.Empty;
            await LoadAsync(CorrespondenceId);
        }, "تم إرسال الرد وتسجيله في سير المعاملة.");
    }

    [RelayCommand]
    private void OpenReturnModal()
    {
        ReturnReason = string.Empty;
        IsReturnModalOpen = true;
    }

    [RelayCommand]
    private void CancelReturn() => IsReturnModalOpen = false;

    [RelayCommand]
    private async Task SubmitReturnAsync()
    {
        if (Timeline?.ActiveCallerRoutingId is not Guid rid) return;
        if (string.IsNullOrWhiteSpace(ReturnReason))
        {
            ErrorMessage = "يرجى ذكر سبب إرجاع المعاملة.";
            return;
        }
        await RunSafeAsync(async () =>
        {
            await _api.ReturnRoutingAsync(rid, ReturnReason.Trim());
            IsReturnModalOpen = false;
            ReturnReason = string.Empty;
            await LoadAsync(CorrespondenceId);
        }, "تم إرجاع المعاملة إلى المُحيل بنجاح.");
    }

    [RelayCommand]
    private async Task ArchiveInfoCopyAsync()
    {
        if (Timeline?.ActiveCallerRoutingId is not Guid rid) return;
        await RunSafeAsync(async () =>
        {
            await _api.ArchiveRoutingCopyAsync(rid);
            await LoadAsync(CorrespondenceId);
        }, "تمت أرشفة نسختك بنجاح.");
    }

    [RelayCommand]
    private async Task ArchiveElectronicAsync()
    {
        if (CorrespondenceId == Guid.Empty) return;
        await RunSafeAsync(async () =>
        {
            await _api.ArchiveElectronicAsync(CorrespondenceId);
            await LoadAsync(CorrespondenceId);
        }, "تمت أرشفة المعاملة وإنهاؤها بنجاح.");
    }

    [RelayCommand]
    private void OpenNewRouting()
    {
        if (Timeline is null) return;
        OpenRoutingRequested?.Invoke(this, new OpenRoutingModalArgs(
            Timeline.CorrespondenceId, Timeline.RegistryNumber, Timeline.Subject, false, null, RoutingMode.ExclusiveTransfer, null));
    }

    [RelayCommand]
    private void OpenInternalAssignment()
    {
        if (Timeline is null) return;
        var parentId = Timeline.ActiveCallerRoutingMode == RoutingMode.SharedNeedsReply ? Timeline.ActiveCallerRoutingId : null;
        OpenRoutingRequested?.Invoke(this, new OpenRoutingModalArgs(
            Timeline.CorrespondenceId, Timeline.RegistryNumber, Timeline.Subject, false, null, RoutingMode.InternalAssignment, parentId));
    }
}
