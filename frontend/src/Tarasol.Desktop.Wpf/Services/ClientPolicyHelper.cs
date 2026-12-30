namespace Tarasol.Desktop.Wpf.Services;

public enum AppScreenKey
{
    Dashboard,
    Notifications,
    InboundRegister,
    OutboundRegister,
    InternalMemos,
    CorrespondenceCard,
    LetterEditor,
    ReferralsInbox,
    RoutingDispatch,
    OverdueSla,
    GlobalSearch,
    Directory,
    ScannerStaging,
    ArchiveBoxes,
    DocumentViewer,
    ReportsHub,
    BarcodeDelivery,
    ExecutiveKpi,
    Profile
}

/// <summary>
/// Client UI helpers for workday preview (Sat-Wed) and password policy strength scoring.
/// </summary>
public static class ClientPolicyHelper
{
    public static DateTime EstimateDueWorkdays(DateTime startLocalDate, int workdays)
    {
        var current = startLocalDate.Date;
        while (current.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
        {
            current = current.AddDays(1);
        }

        var added = 0;
        var target = Math.Max(1, workdays);
        while (added < target)
        {
            current = current.AddDays(1);
            if (current.DayOfWeek is not DayOfWeek.Thursday and not DayOfWeek.Friday)
            {
                added++;
            }
        }
        return current;
    }

    public static (int Score, string LabelAr) EvaluatePasswordStrength(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return (0, "أدخل كلمة المرور");
        }

        if (password.Length < 6)
        {
            return (1, "يجب أن لا تقل كلمة المرور عن 6 خانات.");
        }

        var score = password.Length >= 10 ? 4 : (password.Length >= 8 ? 3 : 2);
        return (score, "✓ كلمة المرور مطابقة للسياسة (6 خانات على الأقل)");
    }
}
