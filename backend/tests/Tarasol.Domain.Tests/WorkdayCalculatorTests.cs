using FluentAssertions;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class WorkdayCalculatorTests
{
    [Fact]
    public void Workweek_Should_Be_Saturday_To_Wednesday_And_Weekend_Thu_Fri()
    {
        // 2026-06-13 is Saturday, 2026-06-18 is Thursday, 2026-06-19 is Friday
        var saturday = new DateOnly(2026, 6, 13);
        var wednesday = new DateOnly(2026, 6, 17);
        var thursday = new DateOnly(2026, 6, 18);
        var friday = new DateOnly(2026, 6, 19);

        saturday.DayOfWeek.Should().Be(DayOfWeek.Saturday);
        WorkdayCalculator.IsWorkday(saturday).Should().BeTrue();
        WorkdayCalculator.IsWorkday(wednesday).Should().BeTrue();
        WorkdayCalculator.IsWorkday(thursday).Should().BeFalse();
        WorkdayCalculator.IsWorkday(friday).Should().BeFalse();

        // Wednesday + 1 workday => Saturday (skips Thu + Fri)
        WorkdayCalculator.AddWorkdays(wednesday, 1).Should().Be(new DateOnly(2026, 6, 20));
        // Saturday - 1 workday => Wednesday
        WorkdayCalculator.AddWorkdays(new DateOnly(2026, 6, 20), -1).Should().Be(wednesday);
        WorkdayCalculator.AddWorkdays(saturday, 0).Should().Be(saturday);
    }

    [Fact]
    public void AddWorkdays_And_CountWorkdays_Should_Skip_OfficialHolidays()
    {
        var tuesday = new DateOnly(2026, 6, 16); // Say national/hijri holiday on Tue
        var holidays = new HashSet<DateOnly> { tuesday, new(2026, 6, 20) }; // Tue + Sat holidays

        // Monday 2026-06-15 + 1 workday: Tue (holiday) skipped -> Wed 2026-06-17
        var next1 = WorkdayCalculator.AddWorkdays(new DateOnly(2026, 6, 15), 1, holidays);
        next1.Should().Be(new DateOnly(2026, 6, 17));

        // Wed 2026-06-17 + 1 workday: Thu/Fri (weekend), Sat 2026-06-20 (holiday) skipped -> Sun 2026-06-21
        var next2 = WorkdayCalculator.AddWorkdays(new DateOnly(2026, 6, 17), 1, holidays);
        next2.Should().Be(new DateOnly(2026, 6, 21));

        WorkdayCalculator.CountWorkdaysBetween(new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 21), holidays)
            .Should().Be(2); // Wed + Sun
        WorkdayCalculator.CountWorkdaysBetween(new DateOnly(2026, 6, 21), new DateOnly(2026, 6, 15))
            .Should().Be(0);
    }

    [Fact]
    public void ComputeDueDateUtc_And_EvaluateSla_Should_Detect_OnTrack_Warning_Overdue_And_CompletedStates()
    {
        // Registered Saturday 2026-06-13 06:00 UTC (09:00 Aden) with 4 workdays SLA => Wed 2026-06-17 14:00 Aden (11:00 UTC)
        var regUtc = new DateTimeOffset(2026, 6, 13, 6, 0, 0, TimeSpan.Zero);
        var dueUtc = WorkdayCalculator.ComputeDueDateUtc(regUtc, 4);

        dueUtc.Should().Be(new DateTimeOffset(2026, 6, 17, 11, 0, 0, TimeSpan.Zero));

        var noDue = WorkdayCalculator.EvaluateSla(regUtc, regUtc, null, 75, false);
        noDue.State.Should().Be(SlaHealthState.NoDueDate);

        // Sunday (+1 workday = 25%) -> OnTrack
        var onTrack = WorkdayCalculator.EvaluateSla(regUtc.AddDays(1), regUtc, dueUtc, 75, false);
        onTrack.State.Should().Be(SlaHealthState.OnTrack);

        // Tuesday (+3 workdays = 75%) -> ApproachingBreach
        var warning = WorkdayCalculator.EvaluateSla(regUtc.AddDays(3), regUtc, dueUtc, 75, false);
        warning.State.Should().Be(SlaHealthState.ApproachingBreach);

        // Saturday next week -> Overdue
        var overdue = WorkdayCalculator.EvaluateSla(new DateTimeOffset(2026, 6, 21, 9, 0, 0, TimeSpan.Zero), regUtc, dueUtc, 75, false);
        overdue.State.Should().Be(SlaHealthState.Overdue);
        overdue.OverdueWorkdays.Should().BeGreaterThan(0);

        // Settled on time vs late
        var okSettled = WorkdayCalculator.EvaluateSla(dueUtc.AddDays(5), regUtc, dueUtc, 75, true, dueUtc.AddHours(-1));
        okSettled.State.Should().Be(SlaHealthState.CompletedOnTime);

        var lateSettled = WorkdayCalculator.EvaluateSla(dueUtc.AddDays(5), regUtc, dueUtc, 75, true, new DateTimeOffset(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));
        lateSettled.State.Should().Be(SlaHealthState.CompletedLate);

        var invalidDays = () => WorkdayCalculator.ComputeDueDateUtc(regUtc, -1);
        invalidDays.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-SLA-DAYS");
    }
}
