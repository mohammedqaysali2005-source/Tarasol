using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-03 Employee Dashboard with server-clock SLA hero card, LiveCharts activity graph & SignalR queue items.
/// </summary>
public sealed partial class DashboardViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private DashboardSummaryDto? _summary;

    [ObservableProperty]
    private string _chartPeriod = "6M"; // "30D", "6M", "Year"

    [ObservableProperty]
    private bool _showInboundSeries = true;

    [ObservableProperty]
    private bool _showOutboundSeries = true;

    [ObservableProperty]
    private bool _showInternalSeries = true;

    [ObservableProperty]
    private string _selectedDrilldownTitle = string.Empty;

    [ObservableProperty]
    private bool _isDrilldownOpen;

    [ObservableProperty]
    private ISeries[] _activitySeries = [];

    [ObservableProperty]
    private Axis[] _xAxes = [new Axis { Labels = [], LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#4D615B") }];

    [ObservableProperty]
    private Axis[] _yAxes = [new Axis { MinLimit = 0, LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#5A6572") }];

    public ObservableCollection<CorrespondenceListItemDto> RecentIncoming { get; } = [];
    public ObservableCollection<CorrespondenceListItemDto> ApproachingSla { get; } = [];
    public ObservableCollection<CorrespondenceListItemDto> DrilldownItems { get; } = [];
    public ObservableCollection<string> ChartPeriodLabels { get; } = [];

    private List<CorrespondenceListItemDto> _cachedVisibleSample = [];
    private IReadOnlyList<ActivitySeriesPointDto> _cachedActivityPoints = [];

    public DashboardViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
    }

    public bool CanViewLeadership =>
        _session.HasPermission("Reports.Read") ||
        string.Equals(_session.CurrentUser?.RoleCode, "ExecutiveLeadership", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(_session.CurrentUser?.RoleCode, "DepartmentManager", StringComparison.OrdinalIgnoreCase);

    public int UnderProcessingCount =>
        Summary is null ? 0 : Math.Max(0, Summary.TotalVisible - Summary.SettledCount);

    public int SlaCompliancePercent
    {
        get
        {
            if (Summary is null || Summary.TotalVisible <= 0) return 100;
            var compliant = Math.Max(0, Summary.TotalVisible - Summary.OverdueCount);
            return (int)Math.Round(compliant * 100.0 / Summary.TotalVisible);
        }
    }

    public double InboundSharePercent => Summary is { TotalVisible: > 0 } s ? Math.Round(s.InboundCount * 100.0 / s.TotalVisible, 1) : 0;
    public double OutboundSharePercent => Summary is { TotalVisible: > 0 } s ? Math.Round(s.OutboundCount * 100.0 / s.TotalVisible, 1) : 0;
    public double InternalSharePercent => Summary is { TotalVisible: > 0 } s ? Math.Round(s.InternalCount * 100.0 / s.TotalVisible, 1) : 0;

    public string OldestOverdueHeadline =>
        ApproachingSla.FirstOrDefault(c => c.SlaHealthState.Equals("Overdue", StringComparison.OrdinalIgnoreCase)) is { } first
            ? $"{first.RegistryNumber} — {first.Subject}"
            : "لا توجد معاملات متأخرة حرجة حالياً";

    public event EventHandler<AppScreenKey>? NavigateRequested;
    public event EventHandler<(AppScreenKey Screen, string? QueueFilter, bool? OverdueOnly)>? FilteredNavigateRequested;
    public event EventHandler<CorrespondenceDirection>? NewCorrespondenceRequested;
    public event EventHandler<Guid>? OpenCorrespondenceRequested;

    partial void OnChartPeriodChanged(string value)
    {
        _ = LoadActivitySeriesAsync();
    }

    partial void OnShowInboundSeriesChanged(bool value) => RebuildChart();
    partial void OnShowOutboundSeriesChanged(bool value) => RebuildChart();
    partial void OnShowInternalSeriesChanged(bool value) => RebuildChart();

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var summaryTask = _api.GetDashboardSummaryAsync();
            var incomingTask = _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Queue = "AssignedToMe", Page = 1, PageSize = 5 });
            var visibleTask = _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 40 });
            var countsTask = _api.GetQueueCountsAsync();
            var seriesTask = _api.GetActivitySeriesAsync(ChartPeriod);

            await Task.WhenAll(summaryTask, incomingTask, visibleTask, countsTask, seriesTask);

            Summary = summaryTask.Result;
            _cachedActivityPoints = seriesTask.Result.Points;
            RecentIncoming.Clear();
            foreach (var item in incomingTask.Result.Items.Take(5))
            {
                RecentIncoming.Add(item);
            }

            _cachedVisibleSample = visibleTask.Result.Items.ToList();
            ApproachingSla.Clear();
            foreach (var item in _cachedVisibleSample
                .Where(c => !c.IsSettled && (c.DueDateUtc.HasValue || c.SlaHealthState != "OnTrack"))
                .OrderBy(c => c.WorkdaysRemaining ?? 99)
                .Take(4))
            {
                ApproachingSla.Add(item);
            }

            OnPropertyChanged(nameof(CanViewLeadership));
            OnPropertyChanged(nameof(UnderProcessingCount));
            OnPropertyChanged(nameof(SlaCompliancePercent));
            OnPropertyChanged(nameof(InboundSharePercent));
            OnPropertyChanged(nameof(OutboundSharePercent));
            OnPropertyChanged(nameof(InternalSharePercent));
            OnPropertyChanged(nameof(OldestOverdueHeadline));

            RebuildChart();
        });
    }

    [RelayCommand]
    private void SetChartPeriod(string period) => ChartPeriod = period;

    [RelayCommand]
    private async Task OpenDrilldownAsync(string periodLabel)
    {
        var point = _cachedActivityPoints.FirstOrDefault(p => string.Equals(p.LabelAr, periodLabel, StringComparison.Ordinal));
        SelectedDrilldownTitle = point is not null
            ? $"معاملات الفترة: {periodLabel} (الإجمالي: {point.TotalCount})"
            : $"معاملات الفترة: {periodLabel}";

        await RunSafeAsync(async () =>
        {
            var res = await _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter
            {
                FromUtc = point?.FromUtc,
                ToUtc = point?.ToUtc,
                HijriYear = point?.HijriMonth is not null ? _session.ActiveHijriYear : null,
                Page = 1,
                PageSize = 15
            });

            DrilldownItems.Clear();
            foreach (var item in res.Items)
            {
                DrilldownItems.Add(item);
            }
            IsDrilldownOpen = true;
        });
    }

    private async Task LoadActivitySeriesAsync()
    {
        try
        {
            var res = await _api.GetActivitySeriesAsync(ChartPeriod);
            _cachedActivityPoints = res.Points;
            RebuildChart();
        }
        catch
        {
            RebuildChart();
        }
    }

    [RelayCommand]
    private void CloseDrilldown() => IsDrilldownOpen = false;

    [RelayCommand]
    private void GoToScreen(AppScreenKey screen) => NavigateRequested?.Invoke(this, screen);

    [RelayCommand]
    private void GoToOverdue() => FilteredNavigateRequested?.Invoke(this, (AppScreenKey.OverdueSla, null, true));

    [RelayCommand]
    private void GoToUnreadQueue() => FilteredNavigateRequested?.Invoke(this, (AppScreenKey.ReferralsInbox, "AssignedToMeUnread", null));

    [RelayCommand]
    private void GoToAllReferrals() => FilteredNavigateRequested?.Invoke(this, (AppScreenKey.ReferralsInbox, "AssignedToMe", null));

    [RelayCommand]
    private void GoToInbound() => NavigateRequested?.Invoke(this, AppScreenKey.InboundRegister);

    [RelayCommand]
    private void CreateNew(CorrespondenceDirection direction) => NewCorrespondenceRequested?.Invoke(this, direction);

    [RelayCommand]
    private void OpenItem(CorrespondenceListItemDto? item)
    {
        if (item is not null)
        {
            OpenCorrespondenceRequested?.Invoke(this, item.Id);
        }
    }

    [RelayCommand]
    private async Task AcknowledgeLatestAsync(CorrespondenceListItemDto? item)
    {
        if (item is null) return;
        await RunSafeAsync(async () =>
        {
            var detail = await _api.GetCorrespondenceDetailAsync(item.Id);
            var pending = detail.Routings.FirstOrDefault(r => r.Status == RoutingStatus.PendingReceipt);
            if (pending is null)
            {
                ErrorMessage = "لا توجد إحالة معلقة بانتظار الاستلام على هذه المعاملة.";
                return;
            }
            await _api.ReceiveRoutingAsync(pending.Id);
            await LoadAsync();
        }, "تم تأكيد استلام الإحالة.");
    }

    private void RebuildChart()
    {
        var points = _cachedActivityPoints;
        string[] labels;
        int[] inSeries;
        int[] outSeries;
        int[] intSeries;

        if (points.Count > 0)
        {
            labels = points.Select(p => p.LabelAr).ToArray();
            inSeries = points.Select(p => p.InboundCount).ToArray();
            outSeries = points.Select(p => p.OutboundCount).ToArray();
            intSeries = points.Select(p => p.InternalCount).ToArray();
        }
        else
        {
            labels = ChartPeriod switch
            {
                "30D" => new[] { "الأسبوع 1", "الأسبوع 2", "الأسبوع 3", "الأسبوع 4" },
                "Year" => new[] { "محرم", "صفر", "ربيع 1", "ربيع 2", "جمادى 1", "جمادى 2", "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة" },
                _ => new[] { "شهر -5", "شهر -4", "شهر -3", "شهر -2", "الشهر السابق", "الشهر الحالي" }
            };
            var buckets = labels.Length;
            inSeries = new int[buckets];
            outSeries = new int[buckets];
            intSeries = new int[buckets];
            if (Summary is not null && buckets > 0)
            {
                inSeries[^1] = Summary.InboundCount;
                outSeries[^1] = Summary.OutboundCount;
                intSeries[^1] = Summary.InternalCount;
            }
        }

        ChartPeriodLabels.Clear();
        foreach (var l in labels) ChartPeriodLabels.Add(l);

        var series = new List<ISeries>();
        if (ShowInboundSeries)
        {
            series.Add(new ColumnSeries<int>
            {
                Name = "الوارد",
                Values = inSeries,
                Fill = new SolidColorPaint(SKColor.Parse("#114B43")),
                MaxBarWidth = 18
            });
        }
        if (ShowOutboundSeries)
        {
            series.Add(new ColumnSeries<int>
            {
                Name = "الصادر",
                Values = outSeries,
                Fill = new SolidColorPaint(SKColor.Parse("#B59454")),
                MaxBarWidth = 18
            });
        }
        if (ShowInternalSeries)
        {
            series.Add(new ColumnSeries<int>
            {
                Name = "الداخلي",
                Values = intSeries,
                Fill = new SolidColorPaint(SKColor.Parse("#2F8578")),
                MaxBarWidth = 18
            });
        }

        ChartTypographyHelper.EnsureInitialized();
        ActivitySeries = [.. series];
        XAxes =
        [
            new Axis
            {
                Labels = labels,
                TextSize = labels.Length > 6 ? 10.5 : 11,
                MinStep = 1,
                ForceStepToMin = true,
                LabelsRotation = labels.Length > 6 ? -15 : 0,
                Padding = new LiveChartsCore.Drawing.Padding(6, 8, 6, 4),
                LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#4D615B")
            }
        ];
        YAxes =
        [
            new Axis
            {
                MinLimit = 0,
                MinStep = 1,
                TextSize = 11,
                LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#5A6572")
            }
        ];
    }
}
