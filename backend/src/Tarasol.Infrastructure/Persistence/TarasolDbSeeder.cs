using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.ValueObjects;

namespace Tarasol.Infrastructure.Persistence;

/// <summary>
/// Core Engine Bootstrap Only (Zero-Seed):
/// Seeds ONLY the 30 static permission definitions, 28 report definitions,
/// the single protected ItSystemAdmin built-in role, the current active Hijri fiscal year + SQL sequences,
/// and core technical SystemSettings. Zero organizational units, employees, users, external entities, or holidays.
/// </summary>
public sealed class TarasolDbSeeder
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly IFiscalSequenceManager _sequenceManager;

    public TarasolDbSeeder(
        TarasolDbContext db,
        IServerClock clock,
        IFiscalSequenceManager sequenceManager)
    {
        _db = db;
        _clock = clock;
        _sequenceManager = sequenceManager;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;

        await EnsureCurrentFiscalYearAsync(utcNow, cancellationToken);
        await EnsureCorePermissionsAndAdminRoleAsync(utcNow, cancellationToken);
        await EnsureCoreSystemSettingsAsync(utcNow, cancellationToken);
        await EnsureAuthorityBrandingAsync(utcNow, cancellationToken);
        await EnsureReportDefinitionsAsync(utcNow, cancellationToken);
    }

    private async Task EnsureAuthorityBrandingAsync(DateTime utcNow, CancellationToken ct)
    {
        if (await _db.AuthorityBrandings.AnyAsync(ct))
        {
            return;
        }

        _db.AuthorityBrandings.Add(new AuthorityBranding(
            countryHeaderLine1: OfficialBrandingDefaults.CountryHeaderLine1,
            authorityNameAr: OfficialBrandingDefaults.AuthorityNameAr,
            authorityShortNameAr: OfficialBrandingDefaults.AuthorityShortNameAr,
            subUnitHeaderAr: OfficialBrandingDefaults.SubUnitHeaderAr,
            nowUtc: utcNow,
            actorUserId: null));
        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureCurrentFiscalYearAsync(DateTime utcNow, CancellationToken ct)
    {
        var currentYear = (short)OfficialHijriDate.FromServerUtc(_clock.UtcNow, 0).Year;
        if (!await _db.FiscalHijriYears.AnyAsync(ct))
        {
            _db.FiscalHijriYears.Add(new FiscalHijriYear(
                currentYear,
                $"السنة الهجرية {currentYear} هـ",
                DateOnly.FromDateTime(utcNow),
                null,
                isActive: true,
                isClosed: false,
                utcNow));
            await _db.SaveChangesAsync(ct);
        }

        var activeYears = await _db.FiscalHijriYears
            .AsNoTracking()
            .Select(y => y.HijriYear)
            .ToListAsync(ct);

        foreach (var yr in activeYears)
        {
            await _sequenceManager.EnsureYearSequencesAsync(yr, ct);
        }
    }

    private async Task EnsureCorePermissionsAndAdminRoleAsync(DateTime utcNow, CancellationToken ct)
    {
        if (!await _db.Permissions.AnyAsync(ct))
        {
            var tabNames = new Dictionary<PermissionTab, (string Prefix, string Label)>
            {
                [PermissionTab.Inbox] = ("Inbox", "سجل الوارد والصادر"),
                [PermissionTab.DraftsAndReply] = ("Correspondence", "القيد والردود"),
                [PermissionTab.Routing] = ("Routing", "الإحالات والمتابعة"),
                [PermissionTab.Archive] = ("Archive", "الأرشيف والصناديق"),
                [PermissionTab.Reports] = ("Reports", "التقارير والباركود"),
                [PermissionTab.DirectoryAndLookups] = ("Directory", "الدليل والجهات")
            };

            var actionNames = new Dictionary<PermissionAction, (string Suffix, string Label)>
            {
                [PermissionAction.Read] = ("Read", "عرض"),
                [PermissionAction.Create] = ("Create", "إنشاء وقيد"),
                [PermissionAction.Edit] = ("Edit", "تعديل وتمرير"),
                [PermissionAction.Delete] = ("Delete", "حذف وأرشفة"),
                [PermissionAction.Export] = ("Export", "طباعة وتصدير")
            };

            var permissions = new List<Permission>(30);
            foreach (var (tab, tInfo) in tabNames)
            {
                foreach (var (action, aInfo) in actionNames)
                {
                    permissions.Add(new Permission(
                        Guid.NewGuid(),
                        $"{tInfo.Prefix}.{aInfo.Suffix}",
                        tab,
                        action,
                        $"{aInfo.Label} — {tInfo.Label}",
                        $"صلاحية {aInfo.Label} ضمن تبويب {tInfo.Label}"));
                }
            }

            _db.Permissions.AddRange(permissions);
            await _db.SaveChangesAsync(ct);
        }

        // Phase 05 idempotent addition: Correspondence.Sign (31st permission)
        var signPerm = await _db.Permissions.FirstOrDefaultAsync(p => p.Code == "Correspondence.Sign", ct);
        if (signPerm is null)
        {
            signPerm = new Permission(
                Guid.NewGuid(),
                "Correspondence.Sign",
                PermissionTab.DraftsAndReply,
                PermissionAction.Sign,
                "توقيع واعتماد إلكتروني — القيد والردود",
                "صلاحية التوقيع الإلكتروني والتصديق الرقمي على الخطابات والوثائق بالـ PKI ورمز PIN");
            _db.Permissions.Add(signPerm);
            await _db.SaveChangesAsync(ct);
        }

        var adminRole = await _db.RoleTemplates
            .FirstOrDefaultAsync(r => r.Code == RoleCodes.ItSystemAdmin, ct);
        if (adminRole is null)
        {
            adminRole = new RoleTemplate(
                RoleCodes.ItSystemAdmin,
                "مسؤول نظام IT",
                "إدارة البنية التحتية والحسابات والأمن والحوكمة عبر البوابة الإدارية.",
                RlsScopeLevel.AuthorityWide,
                SecrecyLevel.TopSecret,
                isAdminAppRole: true,
                isSystemBuiltIn: true,
                utcNow);
            _db.RoleTemplates.Add(adminRole);
            await _db.SaveChangesAsync(ct);

            var allPermissions = await _db.Permissions.AsNoTracking().ToListAsync(ct);
            foreach (var perm in allPermissions)
            {
                _db.RolePermissions.Add(new RolePermission(adminRole.Id, perm.Id, isGranted: true));
            }
            await _db.SaveChangesAsync(ct);
        }
        else if (!await _db.RolePermissions.AnyAsync(rp => rp.RoleTemplateId == adminRole.Id && rp.PermissionId == signPerm.Id, ct))
        {
            _db.RolePermissions.Add(new RolePermission(adminRole.Id, signPerm.Id, isGranted: true));
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureCoreSystemSettingsAsync(DateTime utcNow, CancellationToken ct)
    {
        var defaultBrandingJson = JsonSerializer.Serialize(new
        {
            officialNameAr = OfficialBrandingDefaults.AuthorityNameAr,
            shortNameAr = OfficialBrandingDefaults.AuthorityShortNameAr,
            countryAr = OfficialBrandingDefaults.CountryHeaderLine1,
            headerSubtitleAr = OfficialBrandingDefaults.MinistryHeaderLineAr,
            footerAr = OfficialBrandingDefaults.FooterAddressLineAr,
            logoBase64 = (string?)null
        });

        var defaults = new SystemSetting[]
        {
            new("Authority.NameAr", "Branding", OfficialBrandingDefaults.AuthorityNameAr, "string", "الاسم الرسمي للجهة على الترويسات والمطبوعات", false, true, utcNow),
            new("Authority.ShortNameAr", "Branding", OfficialBrandingDefaults.AuthorityShortNameAr, "string", "الاسم المختصر للجهة في الواجهات والملصقات", false, true, utcNow),
            new("Authority.CountryAr", "Branding", OfficialBrandingDefaults.CountryHeaderLine1, "string", "اسم الدولة / المرجعية العليا في الترويسة", false, true, utcNow),
            new("AuthorityBranding", "Branding", defaultBrandingJson, "json", "بيانات الهوية المؤسسية والترويسة القابلة للتخصيص", false, true, utcNow),
            new("Workweek.WorkDays", "Workweek", "Saturday,Sunday,Monday,Tuesday,Wednesday", "string", "أيام الدوام الرسمي الأسبوعي (السبت إلى الأربعاء)", false, true, utcNow),
            new("Workweek.WeekendDays", "Workweek", "Thursday,Friday", "string", "أيام العطلة الأسبوعية الرسمية", false, false, utcNow),
            new("Calendar.TimezoneId", "HijriCalendar", "Arab Standard Time", "string", "المنطقة الزمنية الرسمية للخادم (UTC+3)", false, false, utcNow),
            new("Security.LockoutMaxAttempts", "Security", "5", "int", "الحد الأقصى لمحاولات الدخول الفاشلة قبل القفل", false, true, utcNow),
            new("Security.LockoutMinutes", "Security", "15", "int", "مدة قفل الحساب بالدقائق بعد تجاوز الحد الأقصى", false, true, utcNow),
            new("Security.PasswordMinLength", "Security", "6", "int", "الحد الأدنى لطول كلمة المرور", false, true, utcNow),
            new("Security.PasswordHistoryCount", "Security", "5", "int", "عدد كلمات المرور السابقة الممنوع إعادة استخدامها", false, true, utcNow),
            new("Dms.MaxAttachmentSizeMb", "Scanning", "25", "int", "الحجم الأقصى للمرفق الواحد بالميجابايت", false, true, utcNow),
            new("Dms.StagingBatchRetentionHours", "Scanning", "24", "int", "مدة بقاء دفعات المسح الضوئي المؤقتة قبل التنظيف", false, true, utcNow),
            new("Ops.DiskWarningPercent", "Backup", "80", "int", "عتبة تحذير امتلاء قرص الخزنة (%)", false, true, utcNow),
            new("Ops.DiskCriticalPercent", "Backup", "90", "int", "عتبة الخطر الحرج لامتلاء القرص (%)", false, true, utcNow),
            new("Registry:NumberingMode", "Registry", "BySecrecy", "string", "نمط الترقيم الذري المركزي (BySecrecy / Unified)", false, true, utcNow),
            new("Print:DefaultLabelSize", "Printing", "LBL-50X25", "string", "مقاس الملصق الحراري الافتراضي", false, true, utcNow),
            new("Dlp.WatermarkMode", "Dlp", "TraceCodeOnly", "string", "وضع عرض البصمة الجنائية (TraceCodeOnly / TraceCodeAndName / MinimalFooterForExternalOfficial)", false, true, utcNow),
            new("Dlp.GridTileOpacity", "Dlp", "0.14", "string", "شفافية شبكة العلامة المائية لمنع التسريب (0.06 إلى 0.25)", false, true, utcNow),
            new("Dlp.WatermarkGridDensity", "Dlp", "4x6", "string", "كثافة شبكة العلامة المائية على ورقة A4 (أعمدة × صفوف)", false, true, utcNow),
            new("Workflow:EnableScopedManagerNotifications", "Workflow", "true", "bool", "تفعيل إشعارات وتواصل المدراء المقيّد ضمن نطاق الإحالة الأولى والمباشرة (BR-COMM-SCOPE)", false, true, utcNow),
            new("Client.LatestVersion", "DesktopUpdates", "2.2.0", "string", "أحدث إصدار منشور لتطبيق الموظفين (WPF)", false, true, utcNow),
            new("Client.MinSupportedVersion", "DesktopUpdates", "2.0.0", "string", "الحد الأدنى للإصدار المسموح لتطبيق الموظفين — ما دونه يُجبر على التحديث", false, true, utcNow),
            new("Client.ReleaseNotesAr", "DesktopUpdates", "تحديثات الأمان والهوية الرسمية وعرض المستندات داخل التطبيق.", "string", "ملخص التغييرات بالعربية المعروض للموظفين عند توفر تحديث", false, true, utcNow),
            new("Client.UpdatesPath", "DesktopUpdates", "/updates", "string", "مسار استضافة ملفات تحديث Velopack على سيرفر المؤسسة (نسبي أو رابط HTTPS كامل)", false, true, utcNow),
            new("Client.UpdateCheckIntervalMinutes", "DesktopUpdates", "60", "int", "الفاصل الزمني بالدقائق للفحص الدوري عن تحديثات تطبيق الموظفين", false, true, utcNow),
            new("Client.AllowDowngrade", "DesktopUpdates", "false", "bool", "السماح مؤقتاً بالرجوع إلى إصدار أقدم عند تنفيذ Rollback من الخادم", false, true, utcNow)
        };

        var existingKeys = (await _db.SystemSettings
            .AsNoTracking()
            .Select(s => s.Key)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toAdd = defaults.Where(d => !existingKeys.Contains(d.Key)).ToList();
        if (toAdd.Count > 0)
        {
            _db.SystemSettings.AddRange(toAdd);
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureReportDefinitionsAsync(DateTime utcNow, CancellationToken ct)
    {
        if (await _db.ReportDefinitions.AnyAsync(ct))
        {
            return;
        }

        var defs = ReportCatalogDefaults.GetDefaultCatalog();

        var order = 1;
        foreach (var d in defs)
        {
            _db.ReportDefinitions.Add(new ReportDefinition(
                d.Code,
                d.GroupNameAr,
                d.TitleAr,
                d.DescriptionAr,
                d.AdminOnly ? "Admin.Governance" : "Reports.Export",
                true,
                d.Code is not ("RPT-22" or "RPT-23" or "RPT-24" or "RPT-25"),
                d.Code is "RPT-24" or "RPT-21" or "RPT-20",
                d.AdminOnly,
                order++,
                utcNow));
        }

        await _db.SaveChangesAsync(ct);
    }
}
