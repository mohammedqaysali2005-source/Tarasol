using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-04 Real-Time Notifications Center ViewModel.
/// </summary>
public sealed partial class NotificationsViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;
    private List<NotificationDto> _allItems = [];

    [ObservableProperty]
    private string _activeFilter = "All";

    public ObservableCollection<NotificationDto> Items { get; } = [];

    public NotificationsViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public event EventHandler<Guid>? OpenCorrespondenceRequested;

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var items = await _api.GetNotificationsAsync(unreadOnly: false);
            _allItems = items.OrderByDescending(n => n.CreatedAtUtc).ToList();
            ApplyFilter();
            await _api.GetQueueCountsAsync();
        });
    }

    [RelayCommand]
    private void SetFilter(string filter)
    {
        ActiveFilter = filter;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Items.Clear();
        IEnumerable<NotificationDto> query = _allItems;
        query = ActiveFilter switch
        {
            "Unread" => query.Where(x => !x.IsRead),
            "Routing" => query.Where(x => x.Category.Contains("Routing", StringComparison.OrdinalIgnoreCase)),
            "Reply" => query.Where(x => x.Category.Contains("Reply", StringComparison.OrdinalIgnoreCase)),
            "Sla" => query.Where(x => x.Category.Contains("Sla", StringComparison.OrdinalIgnoreCase)),
            "Expiry" => query.Where(x => x.Category.Contains("Expir", StringComparison.OrdinalIgnoreCase)),
            _ => query
        };

        foreach (var item in query)
        {
            Items.Add(item);
        }
    }

    [RelayCommand]
    private async Task MarkAsReadAsync(NotificationDto? item)
    {
        if (item is null || item.IsRead)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.MarkNotificationReadAsync(item.Id);
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task MarkAllAsReadAsync()
    {
        await RunSafeAsync(async () =>
        {
            await _api.MarkAllNotificationsReadAsync();
            await LoadAsync();
        }, "تم تحديد جميع الإشعارات كمقروءة.");
    }

    [RelayCommand]
    private async Task OpenItemCorrespondenceAsync(NotificationDto? item)
    {
        if (item is null)
        {
            return;
        }
        if (!item.IsRead)
        {
            var marked = await RunSafeAsync(async () =>
            {
                await _api.MarkNotificationReadAsync(item.Id);
                await LoadAsync();
            });
            if (!marked) return;
        }
        if (item.CorrespondenceId.HasValue)
        {
            OpenCorrespondenceRequested?.Invoke(this, item.CorrespondenceId.Value);
        }
    }
}
