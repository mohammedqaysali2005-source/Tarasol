using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.Services;

public enum SlaHealthState : byte
{
    NoDueDate = 0,
    OnTrack = 1,
    ApproachingBreach = 2,
    Overdue = 3,
    CompletedOnTime = 4,
    CompletedLate = 5
}

public sealed record SlaEvaluationResult(
    SlaHealthState State,
    int ElapsedWorkdays,
    int TotalAllowedWorkdays,
    int RemainingWorkdays,
    int OverdueWorkdays,
    double PercentElapsed);

/// <summary>
/// حاسبة أيام العمل الرسمية في منظومة الإدارة الإلكترونية (السبت إلى الأربعاء) مع استثناء الخميس والجمعة والإجازات الرسمية (BR-01, BR-02).
/// </summary>
public static class WorkdayCalculator
{
    public static readonly TimeSpan ServerUtcOffset = TimeSpan.FromHours(3);
    private static readonly TimeOnly EndOfWorkdayAden = new(14, 0);

    public static bool IsWeekend(DayOfWeek dayOfWeek)
        => dayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday;

    public static bool IsWorkday(DateOnly date, IReadOnlySet<DateOnly>? holidays = null)
    {
        if (IsWeekend(date.DayOfWeek))
        {
            return false;
        }

        return holidays is null || !holidays.Contains(date);
    }

    public static DateOnly AddWorkdays(DateOnly startDate, int workdays, IReadOnlySet<DateOnly>? holidays = null)
    {
        if (workdays == 0)
        {
            return startDate;
        }

        var step = workdays > 0 ? 1 : -1;
        var remaining = Math.Abs(workdays);
        var current = startDate;
        var guard = 0;

        while (remaining > 0)
        {
            current = current.AddDays(step);
            guard++;
            if (guard > 36500)
            {
                throw new DomainRuleException("BR-WORKDAY-GUARD", "تعذر إيجاد يوم عمل صالح ضمن النطاق الزمني.");
            }

            if (IsWorkday(current, holidays))
            {
                remaining--;
            }
        }

        return current;
    }

    public static int CountWorkdaysBetween(DateOnly startDateExclusive, DateOnly endDateInclusive, IReadOnlySet<DateOnly>? holidays = null)
    {
        if (endDateInclusive <= startDateExclusive)
        {
            return 0;
        }

        var count = 0;
        var current = startDateExclusive;
        while (current < endDateInclusive)
        {
            current = current.AddDays(1);
            if (IsWorkday(current, holidays))
            {
                count++;
            }
        }

        return count;
    }

    public static DateTimeOffset ComputeDueDateUtc(DateTimeOffset registeredAtUtc, int targetWorkdays, IReadOnlySet<DateOnly>? holidays = null)
    {
        if (targetWorkdays < 0)
        {
            throw new DomainRuleException("BR-SLA-DAYS", "عدد أيام الاستحقاق لا يمكن أن يكون سالباً.");
        }

        var adenLocalDate = DateOnly.FromDateTime(registeredAtUtc.ToOffset(ServerUtcOffset).DateTime);
        var effectiveStart = IsWorkday(adenLocalDate, holidays) ? adenLocalDate : AddWorkdays(adenLocalDate, 1, holidays);
        var dueAdenDate = targetWorkdays == 0 ? effectiveStart : AddWorkdays(effectiveStart, targetWorkdays, holidays);
        var dueAdenDateTime = dueAdenDate.ToDateTime(EndOfWorkdayAden);
        var dueOffset = new DateTimeOffset(dueAdenDateTime, ServerUtcOffset);
        return dueOffset.ToUniversalTime();
    }

    public static SlaEvaluationResult EvaluateSla(
        DateTimeOffset nowUtc,
        DateTimeOffset registeredAtUtc,
        DateTimeOffset? dueDateUtc,
        int warningThresholdPercent,
        bool isSettled,
        DateTimeOffset? settledAtUtc = null,
        IReadOnlySet<DateOnly>? holidays = null)
    {
        if (!dueDateUtc.HasValue)
        {
            return new SlaEvaluationResult(SlaHealthState.NoDueDate, 0, 0, 0, 0, 0);
        }

        var regDate = DateOnly.FromDateTime(registeredAtUtc.ToOffset(ServerUtcOffset).DateTime);
        var dueDate = DateOnly.FromDateTime(dueDateUtc.Value.ToOffset(ServerUtcOffset).DateTime);
        var totalAllowed = Math.Max(1, CountWorkdaysBetween(regDate, dueDate, holidays));

        var referenceUtc = isSettled && settledAtUtc.HasValue ? settledAtUtc.Value : nowUtc;
        var refDate = DateOnly.FromDateTime(referenceUtc.ToOffset(ServerUtcOffset).DateTime);
        var elapsed = CountWorkdaysBetween(regDate, refDate, holidays);
        var pct = Math.Round((double)elapsed / totalAllowed * 100.0, 2);

        if (isSettled)
        {
            var settledOnTime = referenceUtc <= dueDateUtc.Value;
            var overdue = settledOnTime ? 0 : Math.Max(1, CountWorkdaysBetween(dueDate, refDate, holidays));
            return new SlaEvaluationResult(
                settledOnTime ? SlaHealthState.CompletedOnTime : SlaHealthState.CompletedLate,
                elapsed,
                totalAllowed,
                0,
                overdue,
                pct);
        }

        if (nowUtc > dueDateUtc.Value)
        {
            var overdue = Math.Max(1, CountWorkdaysBetween(dueDate, refDate, holidays));
            return new SlaEvaluationResult(SlaHealthState.Overdue, elapsed, totalAllowed, 0, overdue, pct);
        }

        var remaining = Math.Max(0, CountWorkdaysBetween(refDate, dueDate, holidays));
        var threshold = Math.Clamp(warningThresholdPercent, 10, 99);
        var state = pct >= threshold ? SlaHealthState.ApproachingBreach : SlaHealthState.OnTrack;

        return new SlaEvaluationResult(state, elapsed, totalAllowed, remaining, 0, pct);
    }
}
