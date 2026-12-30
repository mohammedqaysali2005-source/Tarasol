namespace Tarasol.Application.Common.Interfaces;

public sealed record ReportCatalogDefaultItem(
    string Code,
    string GroupNameAr,
    string TitleAr,
    string DescriptionAr,
    bool AdminOnly);

/// <summary>
/// Canonical default catalog metadata and column schemas for reports RPT-01..RPT-28 matching SQL/Dapper datasets.
/// </summary>
public static class ReportCatalogDefaults
{
    public static IReadOnlyList<ReportCatalogDefaultItem> GetDefaultCatalog() =>
    [
        new("RPT-01", "السجلات الرسمية", "السجل العام للوارد والصادر", "كشف شامل لجميع المراسلات الواردة والصادرة والداخلية خلال فترة محددة.", false),
        new("RPT-02", "السجلات الرسمية", "سجل الوارد بالوحدة", "المعاملات الواردة المصنفة حسب الإدارة العامة والقسم.", false),
        new("RPT-03", "السجلات الرسمية", "سجل الصادر بالوحدة", "المعاملات الصادرة المصنفة حسب الوحدة والجهة المستلمة.", false),
        new("RPT-04", "السجلات الرسمية", "سجل المذكرات الداخلية", "حصر المذكرات والمراسلات الداخلية المتبادلة بين الإدارات.", false),
        new("RPT-05", "السجلات الرسمية", "سجل الأرشيف والصناديق", "بيان المعاملات المؤرشفة ومواقع حفظها وأرقام الصناديق والرفوف.", false),
        new("RPT-06", "كشوف التسليم", "تسليم بسيط بالتوقيع", "كشف استلام ورقي مختصر يتضمن عمود التوقيع بالاستلام.", false),
        new("RPT-07", "كشوف التسليم", "تسليم مفصل", "كشف استلام تفصيلي يتضمن الموضوع والمرفقات وتاريخ القيد والمستلم.", false),
        new("RPT-08", "كشوف التسليم", "كشف الإحالات وحركة المعاملة", "خط سير الإحالات الكامل وتواريخ الإرسال والاستلام والإنجاز.", false),
        new("RPT-09", "كشوف التسليم", "الخطابات التي لم تُسلّم", "المعاملات المسجلة أو المحالة التي لم يُؤكَّد استلامها بعد.", false),
        new("RPT-10", "كشوف التسليم", "التسليم الجماعي بالباركود وQR", "محضر تسليم دفعة معاملات مرمّزة بباركود Code-128 وQR.", false),
        new("RPT-11", "المتابعة وSLA", "المعاملات المتأخرة", "المعاملات التي تجاوزت مدة الاستحقاق حسب تقويم العمل الرسمي.", false),
        new("RPT-12", "المتابعة وSLA", "المعاملات واجبة الرد", "المعاملات المفتوحة التي تتطلب رداً رسمياً ولم تُسدّد بعد.", false),
        new("RPT-13", "المتابعة وSLA", "المعلقة وقيد المتابعة", "المعاملات قيد الدراسة أو المقفلة للمراجعة أو المعلقة.", false),
        new("RPT-14", "المتابعة وSLA", "التسديد والربط الثنائي", "سجل ربط الواردات بالصادرات المسدِّدة لها وتواريخ الإغلاق.", false),
        new("RPT-15", "المتابعة وSLA", "مؤشرات الأداء وزمن الإنجاز", "تحليل متوسط أيام الإنجاز ونسب الالتزام بـ SLA لكل إدارة.", false),
        new("RPT-16", "المتابعة وSLA", "اختناقات سير العمل والتصعيد", "مواطن التأخير في الإحالات وحالات التصعيد للقيادة.", false),
        new("RPT-17", "الخلاصات الدورية", "خلاصة البريد اليومي", "موجز البريد الوارد والصادر ليوم عمل محدد.", false),
        new("RPT-18", "الخلاصات الدورية", "الخلاصة الأسبوعية والشهرية", "إحصائيات وملخص حركة المراسلات الأسبوعية والشهرية.", false),
        new("RPT-19", "الخلاصات الدورية", "الخلاصة النصف سنوية والسنوية", "تقرير الأداء التجميعي النصف سنوي والسنوي للسنة الهجرية.", false),
        new("RPT-20", "الخلاصات الدورية", "التعاميم والقرارات", "حصر التعاميم والقرارات الإدارية الصادرة والمعتمدة.", false),
        new("RPT-21", "الخلاصات الدورية", "محاضر الاجتماعات والخطط", "أرشيف وملخص محاضر اللجان والخطط الدورية.", false),
        new("RPT-22", "المطبوعات", "غلاف وسند المعاملة", "ورقة غلاف رسمية شاملة ببيانات القيد والأولوية والباركود.", false),
        new("RPT-23", "المطبوعات", "ملصق الباركود وQR", "ملصق حراري موقّع برمز Code-128 وQR للملفات والمظاريف.", false),
        new("RPT-24", "المطبوعات", "الخطاب الرسمي من القالب", "مستند خطاب رسمي منسق جاهز للطباعة بصيغة PDF أو DOCX.", false),
        new("RPT-25", "المطبوعات", "إيصال استلام للمراجع الخارجي", "سند إثبات استلام رسمي يُسلّم للجهة الخارجية أو المراجع.", false),
        new("RPT-26", "الرقابة والأرشيف", "سجل حركة المعاملات", "بيان المسار الرقابي لحركات فتح وتعديل وإحالة المعاملات.", false),
        new("RPT-27", "الرقابة والأرشيف", "انتهاء الوثائق الأرشيفية", "قائمة الصناديق والملفات التي حان موعد فرزها أو إتلافها.", false),
        new("RPT-28", "الحوكمة والأمن الإداري", "تقرير الحوكمة وسجل الرقابة والأمن", "تقرير حصري لإدارة تقنية المعلومات يشمل الدخول والموافقات والتنبيهات الأمنية.", true)
    ];

    public static ReportCatalogDefaultItem? GetDefaultDefinition(string reportCode) =>
        GetDefaultCatalog().FirstOrDefault(r => string.Equals(r.Code, reportCode?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<ReportColumnConfigDto> GetDefaultColumns(string reportCode)
    {
        var code = (reportCode ?? string.Empty).Trim().ToUpperInvariant();
        string[] labels = code switch
        {
            "RPT-06" => ["رقم القيد", "النوع", "الموضوع", "الإدارة / الجهة", "التاريخ الهجري", "توقيع المستلم"],
            "RPT-05" or "RPT-27" => ["رقم الصندوق", "عنوان الصندوق", "موقع الرف", "رمز الملف", "رقم القيد", "الموضوع", "سنة انتهاء الحفظ", "الحالة"],
            "RPT-08" or "RPT-16" => ["رقم القيد", "الموضوع", "م", "من وحدة", "إلى وحدة", "الصفة", "تاريخ الإحالة", "الحالة", "مستوى التصعيد"],
            "RPT-15" => ["الإدارة العامة", "إجمالي المعاملات", "المسددة", "المتأخرة عن SLA", "متوسط أيام العمل (السبت-الأربعاء)", "نسبة الإنجاز %"],
            "RPT-26" or "RPT-28" => ["الوقت المركزي UTC", "المستخدم", "الإجراء", "الكيان / التطبيق", "المعرّف / IP", "البيان"],
            "RPT-22" or "RPT-23" or "RPT-24" or "RPT-25" => ["البند", "القيمة"],
            _ => ["رقم القيد", "التصنيف", "الموضوع", "الوحدة المالكة", "الجهة الخارجية", "التاريخ الهجري", "الأولوية", "الحالة", "المرفقات"]
        };

        return labels.Select((label, idx) => new ReportColumnConfigDto(
            Key: $"col_{idx}",
            LabelAr: label,
            Visible: true,
            Order: idx,
            WidthWeight: label.Contains("الموضوع") || label.Contains("البيان") ? 1.7f
                : label.Contains("المعرّف") ? 1.55f
                : label.Contains("الكيان") ? 1.35f
                : label.Contains("الوقت") ? 1.15f
                : label.Contains("المستخدم") ? 0.85f
                : 1f))
            .ToList();
    }

    public static bool IsRoleAllowed(string? allowedRoleCodesJson, string? userRoleCode)
    {
        if (string.IsNullOrWhiteSpace(allowedRoleCodesJson))
        {
            return true;
        }

        try
        {
            var roles = System.Text.Json.JsonSerializer.Deserialize<List<string>>(allowedRoleCodesJson);
            if (roles is null || roles.Count == 0)
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(userRoleCode)
                   && roles.Any(r => string.Equals(r, userRoleCode, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }
}
