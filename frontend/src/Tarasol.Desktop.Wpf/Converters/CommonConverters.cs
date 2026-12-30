using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Tarasol.Desktop.Wpf.Converters;

/// <summary>
/// Converts booleans to <see cref="Visibility"/>. Pass ConverterParameter="Invert" to negate.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value is Visibility v && v == Visibility.Visible;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }
        return visible;
    }
}

/// <summary>
/// Negates a boolean value.
/// </summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && !b;
}

/// <summary>
/// Shows content when value is non-null and non-empty; pass ConverterParameter="Invert" to reverse.
/// </summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value switch
        {
            null => false,
            string s => !string.IsNullOrWhiteSpace(s),
            _ => true
        };

        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Shows content when integer count &gt; 0 (or zero when ConverterParameter="Invert").
/// </summary>
public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var count = value switch
        {
            int i => i,
            long l => (int)l,
            _ => 0
        };
        var visible = count > 0;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Compares string representation of value against ConverterParameter (case-insensitive).
/// </summary>
public sealed class EqualityToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var left = value?.ToString() ?? string.Empty;
        var right = parameter?.ToString() ?? string.Empty;
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates backend correspondence status codes (numeric 1..8 or enum name) to official Arabic labels.
/// </summary>
public sealed class CorrespondenceStatusToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var code = value?.ToString()?.Trim() ?? string.Empty;
        return code.ToLowerInvariant() switch
        {
            "0" or "draft" => "مسودة",
            "1" or "registered" => "مقيد",
            "2" or "understudy" or "underprocessing" or "inprogress" => "قيد الدراسة",
            "3" or "routed" => "محال",
            "4" or "replied" => "تم الرد",
            "5" or "delivered" => "تم التسليم",
            "6" or "settled" => "مسوّى ومنجز",
            "7" or "archived" => "مؤرشف",
            "8" or "closed" => "مغلق",
            "awaitingreply" => "بانتظار الرد",
            "cancelled" => "ملغى",
            "" => "—",
            _ => code
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Maps correspondence status code to semantic foreground or background brush (parameter="Bg" for background).
/// </summary>
public sealed class CorrespondenceStatusToBrushConverter : IValueConverter
{
    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static readonly SolidColorBrush BgForest = Freeze("#E7F1EF");
    private static readonly SolidColorBrush FgForest = Freeze("#114B43");
    private static readonly SolidColorBrush BgGold = Freeze("#EFE4C9");
    private static readonly SolidColorBrush FgGold = Freeze("#85682D");
    private static readonly SolidColorBrush BgInfo = Freeze("#EBF3FA");
    private static readonly SolidColorBrush FgInfo = Freeze("#1E4E79");
    private static readonly SolidColorBrush BgWarn = Freeze("#FEF3C7");
    private static readonly SolidColorBrush FgWarn = Freeze("#92400E");
    private static readonly SolidColorBrush BgSuccess = Freeze("#E6F4EE");
    private static readonly SolidColorBrush FgSuccess = Freeze("#166534");
    private static readonly SolidColorBrush BgDanger = Freeze("#FEECEB");
    private static readonly SolidColorBrush FgDanger = Freeze("#9E2A2B");
    private static readonly SolidColorBrush BgMuted = Freeze("#F3EFE6");
    private static readonly SolidColorBrush FgMuted = Freeze("#4D615B");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isBg = string.Equals(parameter as string, "Bg", StringComparison.OrdinalIgnoreCase);
        var code = value?.ToString()?.Trim().ToLowerInvariant() ?? string.Empty;
        return code switch
        {
            "1" or "registered" or "5" or "delivered" or "6" or "settled" => isBg ? BgSuccess : FgSuccess,
            "2" or "understudy" or "underprocessing" or "3" or "routed" => isBg ? BgInfo : FgInfo,
            "awaitingreply" => isBg ? BgWarn : FgWarn,
            "4" or "replied" => isBg ? BgForest : FgForest,
            "7" or "archived" or "8" or "closed" => isBg ? BgGold : FgGold,
            "cancelled" => isBg ? BgDanger : FgDanger,
            _ => isBg ? BgMuted : FgMuted
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates direction enum values to Arabic.
/// </summary>
public sealed class CorrespondenceDirectionToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "inbound" or "incoming" => "وارد",
            "2" or "outbound" or "outgoing" => "صادر",
            "3" or "internal" => "مذكرة داخلية",
            "circular" => "تعميم",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates priority values to Arabic labels.
/// </summary>
public sealed class PriorityToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "normal" => "عادي",
            "2" or "important" => "هام",
            "3" or "urgent" => "عاجل",
            "4" or "veryurgent" or "immediate" => "فوري وعاجل جداً",
            "" or null => "عادي",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Maps priority levels to authoritative ink or soft badge background brushes.
/// </summary>
public sealed class PriorityToBrushConverter : IValueConverter
{
    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static readonly SolidColorBrush UrgentFg = Freeze("#B45309");
    private static readonly SolidColorBrush UrgentBg = Freeze("#FEF3C7");
    private static readonly SolidColorBrush VeryUrgentFg = Freeze("#9E2A2B");
    private static readonly SolidColorBrush VeryUrgentBg = Freeze("#FEECEB");
    private static readonly SolidColorBrush ImportantFg = Freeze("#1E4E79");
    private static readonly SolidColorBrush ImportantBg = Freeze("#EBF3FA");
    private static readonly SolidColorBrush NormalFg = Freeze("#4D615B");
    private static readonly SolidColorBrush NormalBg = Freeze("#F3EFE6");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isBg = string.Equals(parameter as string, "Bg", StringComparison.OrdinalIgnoreCase);
        return (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "2" or "important" => isBg ? ImportantBg : ImportantFg,
            "3" or "urgent" => isBg ? UrgentBg : UrgentFg,
            "4" or "veryurgent" or "immediate" => isBg ? VeryUrgentBg : VeryUrgentFg,
            _ => isBg ? NormalBg : NormalFg
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates secrecy level values to Arabic labels.
/// </summary>
public sealed class SecrecyToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "public" or "normal" => "عام",
            "2" or "restricted" => "خاص / مقيد",
            "3" or "secret" or "confidential" => "سري",
            "4" or "topsecret" => "سري للغاية",
            "" or null => "عام",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates SLA tracking states to Arabic labels.
/// </summary>
public sealed class SlaStatusToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "ontrack" or "compliant" => "ضمن المهلة",
            "approachingbreach" or "duesoon" or "warning" => "يقترب الانتهاء",
            "overdue" or "breached" => "متأخر عن المهلة",
            "completed" or "settled" => "منجز",
            "completedontime" => "منجز ضمن المهلة",
            "completedlate" => "منجز بعد المهلة",
            "paused" or "locked" => "متوقف / مقفل",
            "none" or "notsla" or "noduedate" => "بدون مهلة",
            "" or null => "غير محدد",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Converts UTC DateTime/DateTimeOffset to Server Local Time (UTC+03:00).
/// </summary>
public sealed class UtcToLocalDateTimeConverter : IValueConverter
{
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(3);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        DateTimeOffset dto;
        switch (value)
        {
            case DateTimeOffset d:
                dto = d.ToOffset(LocalOffset);
                break;
            case DateTime dt:
                var utc = dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                dto = new DateTimeOffset(utc).ToOffset(LocalOffset);
                break;
            case string s when DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed):
                dto = parsed.ToOffset(LocalOffset);
                break;
            default:
                return "—";
        }

        var format = parameter as string;
        if (string.IsNullOrWhiteSpace(format))
        {
            format = "yyyy/MM/dd HH:mm";
        }
        return dto.ToString(format, CultureInfo.InvariantCulture);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Resolves an application resource key (e.g. Geometry icon key) dynamically for MVVM data templates.
/// </summary>
public sealed class ResourceLookupConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string key && !string.IsNullOrWhiteSpace(key))
        {
            return Application.Current?.TryFindResource(key);
        }
        return null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Colors each bar (parameter 1..4) of the 4-segment password strength meter.
/// </summary>
public sealed class PasswordScoreBarBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush InactiveBrush = Create("#E5DEC9");
    private static readonly SolidColorBrush WeakBrush = Create("#B91C1C");
    private static readonly SolidColorBrush FairBrush = Create("#B45309");
    private static readonly SolidColorBrush GoodBrush = Create("#0369A1");
    private static readonly SolidColorBrush StrongBrush = Create("#047857");

    private static SolidColorBrush Create(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var score = value is int s ? s : 0;
        var bar = int.TryParse(parameter?.ToString(), out var p) ? p : 1;
        if (score < bar) return InactiveBrush;
        return score switch
        {
            1 => WeakBrush,
            2 => FairBrush,
            3 => GoodBrush,
            _ => StrongBrush
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates routing action types to official Arabic labels.
/// </summary>
public sealed class RoutingActionTypeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "forward" => "إحالة للتنفيذ",
            "2" or "referforopinion" => "إحالة لإبداء الرأي",
            "3" or "returnforrevision" => "إعادة للمراجعة والتصحيح",
            "4" or "cccopy" => "صورة للمتابعة والعلم",
            "5" or "reassign" => "إعادة تكليف",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates routing step status values to Arabic labels.
/// </summary>
public sealed class RoutingStatusToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "pendingreceipt" => "بانتظار الاستلام",
            "2" or "received" => "مستلمة",
            "3" or "inprogress" => "قيد المعالجة",
            "4" or "completed" => "تمت / منجزة",
            "5" or "returned" => "مُرجعة",
            "6" or "escalated" => "متأخرة / مصعّدة",
            "7" or "archivedcopy" => "مؤرشفة (نسخة)",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates scanner storage mode enums to Arabic labels.
/// </summary>
public sealed class AttachmentScanModeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "singlepage" => "صورة منفصلة لكل صفحة",
            "2" or "multipage" => "ملف مدمج (PDF)",
            "3" or "batchstaging" => "حفظ في حزمة التجهيز السريع",
            "4" or "digitalupload" => "رفع رقمي مباشر",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates WIA scanner color mode options to Arabic labels.
/// </summary>
public sealed class ColorModeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "color" => "ألوان كاملة",
            "grayscale" => "تدرج رمادي",
            "blackandwhite" => "أبيض وأسود",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates thermal barcode label size codes to Arabic labels.
/// </summary>
public sealed class LabelSizeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "lbl-50x25" => "50×25 مم (قياسي)",
            "lbl-70x35" => "70×35 مم (موسع)",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates notification category codes to Arabic labels.
/// </summary>
public sealed class NotificationCategoryToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "routing" or "routingreceived" => "إحالة",
            "reply" or "replyposted" => "رد",
            "sla" or "slabreach" or "slawarning" => "مهلة إنجاز",
            "expiry" or "documentexpiring" => "انتهاء وثيقة",
            "security" or "securityalert" or "securitypinlockout" or "securitytamperalert" => "أمني",
            "system" => "النظام",
            "" or null => "عام",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates reference lookup category names to Arabic labels.
/// </summary>
public sealed class LookupCategoryToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "documenttype" => "نوع الوثيقة",
            "lockreason" => "سبب قفل الإتاحة",
            "governorate" => "المحافظة",
            "classification" => "التصنيف الإداري",
            "sourcetype" => "المصدر",
            "externalentitytype" => "نوع الجهة الخارجية",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates correspondence history event types to Arabic labels.
/// </summary>
public sealed class HistoryEventTypeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "registered" or "register" or "created" or "create" => "قيد وإنشاء",
            "updated" or "update" => "تعديل البيانات",
            "attachmentadded" or "attachmentuploaded" or "attach" => "إرفاق وثيقة",
            "attachmentdeleted" => "حذف مرفق",
            "routed" or "route" => "توجيه وإحالة",
            "received" or "routingreceived" => "تأكيد استلام",
            "completed" or "routingcompleted" => "إنجاز الإحالة",
            "routingreply" => "رد على إحالة",
            "routingreturned" => "إرجاع إلى المُحيل",
            "archivecopy" => "أرشفة نسخة اطلاع",
            "responsibilityreturned" => "عودة المسؤولية للمُحيل",
            "noteadded" or "note" => "إضافة ملاحظة",
            "scopednotification" => "إشعار متابعة مقيد",
            "locked" or "lock" => "قفل الإتاحة",
            "unlocked" or "unlock" => "فتح الإتاحة",
            "dueextended" or "extend" or "extendduedate" => "تمديد المهلة",
            "settled" or "settle" => "تسديد وإغلاق",
            "delivered" or "deliver" => "توثيق التسليم",
            "recipientdelivered" => "تسليم لمستلم",
            "softdelete" or "deleted" => "حذف منطقي",
            "archived" or "archive" => "حفظ بالأرشيف",
            "signed" or "sign" or "signature" => "توقيع إلكتروني",
            "revoked" or "signaturerevoked" => "إبطال توقيع",
            "replylinked" or "replied" => "ربط صادر جوابي",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates attachment MIME types into readable Arabic file descriptions.
/// </summary>
public sealed class MimeTypeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "application/pdf" => "مستند PDF",
            "image/png" => "صورة PNG",
            "image/jpeg" or "image/jpg" => "صورة JPEG",
            "image/tiff" => "صورة TIFF",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "مستند Word",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => "جدول Excel",
            "" or null => "ملف",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class DigitalSignatureStatusToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToLowerInvariant() switch
        {
            "valid" => "سارٍ ومعتمد",
            "revokedbyreissue" => "مُبطَل لإعادة الإصدار",
            "revoked" => "مُبطَل",
            "superseded" => "مُستبدَل",
            "" or null => "—",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Translates referral modes to simple Arabic business labels.
/// </summary>
public sealed class RoutingModeToArabicConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value?.ToString()?.Trim().ToLowerInvariant()) switch
        {
            "1" or "exclusivetransfer" => "إحالة غير مشتركة",
            "2" or "sharedneedsreply" => "مشتركة تحتاج رداً",
            "3" or "sharedforinfo" => "مشتركة للاطلاع",
            "4" or "returntosender" => "إرجاع إلى المُحيل",
            "5" or "internalassignment" => "تكليف موظف داخل الجهة",
            "" or null => "إحالة",
            var other => other
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
