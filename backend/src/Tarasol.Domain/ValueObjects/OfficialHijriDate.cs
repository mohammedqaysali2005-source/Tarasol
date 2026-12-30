using System.Globalization;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.ValueObjects;

/// <summary>
/// تقويم هجري يمني يعتمد التوقيت المركزي للخادم (Asia/Aden UTC+3) مع دعم إزاحة الرؤية الشرعية (-2 إلى +2 يوم).
/// </summary>
public readonly record struct OfficialHijriDate : IComparable<OfficialHijriDate>
{
    private static readonly HijriCalendar Calendar = new() { HijriAdjustment = 0 };

    private static readonly string[] ArabicMonthNames =
    [
        "محرم", "صفر", "ربيع الأول", "ربيع الثاني",
        "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان",
        "رمضان", "شوال", "ذو القعدة", "ذو الحجة"
    ];

    public static readonly TimeSpan ServerUtcOffset = TimeSpan.FromHours(3);

    public int Year { get; }
    public int Month { get; }
    public int Day { get; }

    public OfficialHijriDate(int year, int month, int day)
    {
        if (year is < 1350 or > 1600)
        {
            throw new DomainRuleException("BR-HIJRI-YEAR", $"السنة الهجرية ({year}) خارج النطاق المعتمد.");
        }

        if (month is < 1 or > 12)
        {
            throw new DomainRuleException("BR-HIJRI-MONTH", $"الشهر الهجري ({month}) يجب أن يكون بين 1 و 12.");
        }

        var maxDays = Calendar.GetDaysInMonth(year, month);
        if (day < 1 || day > maxDays)
        {
            throw new DomainRuleException("BR-HIJRI-DAY", $"اليوم الهجري ({day}) غير صالح للشهر {month} سنة {year}.");
        }

        Year = year;
        Month = month;
        Day = day;
    }

    public static OfficialHijriDate FromServerUtc(DateTimeOffset utcNow, int adjustmentDays = 0)
    {
        ValidateAdjustment(adjustmentDays);
        var adenLocal = utcNow.ToOffset(ServerUtcOffset).DateTime.Date;
        var adjustedGregorian = adenLocal.AddDays(adjustmentDays);

        var hYear = Calendar.GetYear(adjustedGregorian);
        var hMonth = Calendar.GetMonth(adjustedGregorian);
        var hDay = Calendar.GetDayOfMonth(adjustedGregorian);
        return new OfficialHijriDate(hYear, hMonth, hDay);
    }

    public static OfficialHijriDate FromGregorianDate(DateOnly gregorianDate, int adjustmentDays = 0)
    {
        ValidateAdjustment(adjustmentDays);
        var dt = gregorianDate.ToDateTime(TimeOnly.MinValue).AddDays(adjustmentDays);
        return new OfficialHijriDate(Calendar.GetYear(dt), Calendar.GetMonth(dt), Calendar.GetDayOfMonth(dt));
    }

    public DateOnly ToGregorianDate(int adjustmentDays = 0)
    {
        ValidateAdjustment(adjustmentDays);
        var gregorian = Calendar.ToDateTime(Year, Month, Day, 0, 0, 0, 0);
        return DateOnly.FromDateTime(gregorian.AddDays(-adjustmentDays));
    }

    public static OfficialHijriDate Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainRuleException("BR-HIJRI-PARSE", "التاريخ الهجري مطلوب.");
        }

        var parts = value.Trim().Split('-', '/');
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var d))
        {
            throw new DomainRuleException("BR-HIJRI-PARSE", $"صيغة التاريخ الهجري غير صالحة: {value}");
        }

        return new OfficialHijriDate(y, m, d);
    }

    public string ToIsoString()
        => string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}-{Day:D2}");

    public string ToArabicDisplayString()
        => string.Create(CultureInfo.InvariantCulture, $"{Day} {ArabicMonthNames[Month - 1]} {Year} هـ");

    public string MonthNameAr => ArabicMonthNames[Month - 1];

    public override string ToString() => ToIsoString();

    public int CompareTo(OfficialHijriDate other)
    {
        var yCmp = Year.CompareTo(other.Year);
        if (yCmp != 0) return yCmp;
        var mCmp = Month.CompareTo(other.Month);
        return mCmp != 0 ? mCmp : Day.CompareTo(other.Day);
    }

    private static void ValidateAdjustment(int adjustmentDays)
    {
        if (adjustmentDays is < -2 or > 2)
        {
            throw new DomainRuleException("BR-HIJRI-OFFSET", "إزاحة التقويم الهجري محصورة بين -2 و +2 يوم.");
        }
    }
}
