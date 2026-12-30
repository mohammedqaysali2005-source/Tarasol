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
/// SCR-23 Executive KPI & Department Bottleneck SLA Analytics ViewModel.
/// </summary>
public sealed partial class ExecutiveKpiViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;

    [ObservableProperty]
    private ISeries[] _departmentSeries = [];

    [ObservableProperty]
    private Axis[] _yAxes = [new Axis { Labels = [], LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#17202A") }];

    [ObservableProperty]
    private Axis[] _xAxes = [new Axis { MinLimit = 0, LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#5A6572") }];

    public ObservableCollection<SlaAnalyticsRowDto> AnalyticsRows { get; } = [];

    public ExecutiveKpiViewModel(ITarasolApiClient api)
    {
        _api = api;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var rows = await _api.GetSlaAnalyticsAsync();
            AnalyticsRows.Clear();
            foreach (var r in rows.OrderByDescending(x => x.OverdueCount))
            {
                AnalyticsRows.Add(r);
            }

            var labels = AnalyticsRows.Select(r => r.DepartmentNameAr).ToArray();
            var totalCounts = AnalyticsRows.Select(r => r.TotalCount).ToArray();
            var overdueCounts = AnalyticsRows.Select(r => r.OverdueCount).ToArray();

            DepartmentSeries =
            [
                new RowSeries<int>
                {
                    Name = "إجمالي المعاملات",
                    Values = totalCounts,
                    Fill = new SolidColorPaint(SKColor.Parse("#114B43")),
                    MaxBarWidth = 18
                },
                new RowSeries<int>
                {
                    Name = "متجاوزة للمهلة",
                    Values = overdueCounts,
                    Fill = new SolidColorPaint(SKColor.Parse("#B91C1C")),
                    MaxBarWidth = 18
                }
            ];

            ChartTypographyHelper.EnsureInitialized();
            YAxes = [new Axis { Labels = labels, TextSize = 11.5, MinStep = 1, ForceStepToMin = true, LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#17202A") }];
            XAxes = [new Axis { MinLimit = 0, MinStep = 1, TextSize = 11, LabelsPaint = ChartTypographyHelper.CreateLabelPaint("#5A6572") }];
        });
    }
}
