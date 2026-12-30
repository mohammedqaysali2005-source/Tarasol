using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Services;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

public sealed class HijriClockService : IHijriClockService
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;

    public HijriClockService(TarasolDbContext db, IServerClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<(short ActiveHijriYear, string TodayHijriIso, DateTimeOffset ServerUtcNow, IReadOnlySet<DateOnly> Holidays)> GetCalendarContextAsync(
        CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow;
        var activeYear = await _db.FiscalHijriYears
            .AsNoTracking()
            .Where(y => y.IsActive && !y.IsClosed)
            .Select(y => (short?)y.HijriYear)
            .FirstOrDefaultAsync(cancellationToken)
            ?? (short)OfficialHijriDate.FromServerUtc(utcNow, 0).Year;

        var todayHijri = await ToHijriIsoAsync(utcNow, cancellationToken);

        var holidayRows = await _db.OfficialHolidays
            .AsNoTracking()
            .Select(h => new { h.HolidayDateGregorian, h.IsRecurringYearly })
            .ToListAsync(cancellationToken);

        var todayG = DateOnly.FromDateTime(utcNow.Add(WorkdayCalculator.ServerUtcOffset).DateTime);
        var holidayDates = new HashSet<DateOnly>();
        foreach (var h in holidayRows)
        {
            holidayDates.Add(h.HolidayDateGregorian);
            if (!h.IsRecurringYearly)
            {
                continue;
            }

            for (var yr = todayG.Year - 1; yr <= todayG.Year + 2; yr++)
            {
                var maxDay = DateTime.DaysInMonth(yr, h.HolidayDateGregorian.Month);
                var day = Math.Min(h.HolidayDateGregorian.Day, maxDay);
                holidayDates.Add(new DateOnly(yr, h.HolidayDateGregorian.Month, day));
            }
        }

        return (activeYear, todayHijri, utcNow, holidayDates);
    }

    public async Task<string> ToHijriIsoAsync(DateTimeOffset utcTime, CancellationToken cancellationToken = default)
    {
        var baseHijri = OfficialHijriDate.FromServerUtc(utcTime, 0);
        var offset = await _db.HijriAdjustmentRules
            .AsNoTracking()
            .Where(r => r.HijriYear == (short)baseHijri.Year && r.HijriMonth == (byte)baseHijri.Month)
            .Select(r => (int?)r.OffsetDays)
            .FirstOrDefaultAsync(cancellationToken) ?? 0;

        return OfficialHijriDate.FromServerUtc(utcTime, Math.Clamp(offset, -2, 2)).ToIsoString();
    }
}
