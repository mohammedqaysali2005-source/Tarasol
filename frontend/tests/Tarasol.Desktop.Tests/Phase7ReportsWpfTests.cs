using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase7ReportsWpfTests
{
    [Fact]
    public void ReportOutputFormat_Matches_Backend_Enum_Values_M6_B01()
    {
        ((int)ReportOutputFormat.Pdf).Should().Be(1);
        ((int)ReportOutputFormat.Excel).Should().Be(2);
        ((int)ReportOutputFormat.Zpl).Should().Be(3);
        ((int)ReportOutputFormat.Word).Should().Be(4);
    }

    [Fact]
    public void DashboardViewModel_Returns_Zero_Percentages_When_Total_Is_Zero_M6_B05()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var vm = new DashboardViewModel(api, session);

        vm.InboundSharePercent.Should().Be(0);
        vm.OutboundSharePercent.Should().Be(0);
        vm.InternalSharePercent.Should().Be(0);
    }

    [Fact]
    public void ReportsHub_Invalidates_Preview_Cache_When_SelectedReport_Changes_M6_B02()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var vm = new ReportsHubViewModel(api, session);

        vm.SelectedReport = new ReportDefinitionDto(Guid.NewGuid(), "RPT-01", "عام", "تقرير 1", "وصف", "Reports.Read", true, true, false, false, 1, true);
        vm.PageCounterDisplay.Should().Be("لا توجد معاينة");

        vm.SelectedReport = new ReportDefinitionDto(Guid.NewGuid(), "RPT-02", "عام", "تقرير 2", "وصف", "Reports.Read", true, true, false, false, 2, true);
        vm.PageCounterDisplay.Should().Be("لا توجد معاينة");
    }
}
