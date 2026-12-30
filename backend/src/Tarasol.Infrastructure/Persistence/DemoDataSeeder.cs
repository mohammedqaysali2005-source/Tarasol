using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;

namespace Tarasol.Infrastructure.Persistence;

/// <summary>
/// Starter Templates & Development Demo Seeder (--seed-demo in Development/Test ONLY).
/// Production clean install runs ONLY TarasolDbSeeder (Zero-Seed), then IT Admin optionally triggers starter templates or imports Excel.
/// </summary>
public sealed class DemoDataSeeder
{
    private readonly TarasolDbContext _db;
    private readonly TarasolDbSeeder _coreSeeder;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IServerClock _clock;
    private readonly IConfiguration _configuration;
    private readonly IFiscalSequenceManager _sequenceManager;

    public DemoDataSeeder(
        TarasolDbContext db,
        TarasolDbSeeder coreSeeder,
        IPasswordHasher passwordHasher,
        IServerClock clock,
        IConfiguration configuration,
        IFiscalSequenceManager sequenceManager)
    {
        _db = db;
        _coreSeeder = coreSeeder;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _configuration = configuration;
        _sequenceManager = sequenceManager;
    }

    public async Task InstallStarterTemplatesAsync(Guid? actorUserId = null, CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        await EnsureOperationalRolesAsync(utcNow, actorUserId, cancellationToken);
        await EnsureStarterConfigTemplatesAsync(utcNow, actorUserId, cancellationToken);
    }

    public async Task SeedDemoAsync(CancellationToken cancellationToken = default)
    {
        await _coreSeeder.SeedAsync(cancellationToken);

        var utcNow = _clock.UtcNow.UtcDateTime;

        await EnsureDemoFiscalYearsAsync(utcNow, cancellationToken);
        await InstallStarterTemplatesAsync(null, cancellationToken);
        await EnsureDemoBrandingAndSettingsAsync(utcNow, cancellationToken);
        await EnsureDemoOrganizationAndUsersAsync(utcNow, cancellationToken);
        await EnsureDemoHolidaysAsync(utcNow, cancellationToken);
        await EnsureDemoExternalEntitiesAsync(utcNow, cancellationToken);
    }

    private async Task EnsureDemoFiscalYearsAsync(DateTime utcNow, CancellationToken ct)
    {
        var demoYears = new[]
        {
            (Year: (short)1446, Name: "السنة الهجرية 1446 هـ", Start: new DateOnly(2024, 7, 7), End: (DateOnly?)new DateOnly(2025, 6, 25), Active: false, Closed: true),
            (Year: (short)1447, Name: "السنة الهجرية 1447 هـ", Start: new DateOnly(2025, 6, 26), End: (DateOnly?)new DateOnly(2026, 6, 15), Active: false, Closed: true),
            (Year: (short)1448, Name: "السنة الهجرية 1448 هـ", Start: new DateOnly(2026, 6, 16), End: (DateOnly?)null, Active: true, Closed: false)
        };

        var existingYears = await _db.FiscalHijriYears.ToDictionaryAsync(y => y.HijriYear, ct);
        foreach (var spec in demoYears)
        {
            if (!existingYears.ContainsKey(spec.Year))
            {
                _db.FiscalHijriYears.Add(new FiscalHijriYear(
                    spec.Year, spec.Name, spec.Start, spec.End, spec.Active, spec.Closed, utcNow));
            }
        }
        await _db.SaveChangesAsync(ct);

        foreach (var spec in demoYears)
        {
            await _sequenceManager.EnsureYearSequencesAsync(spec.Year, ct);
        }
    }

    private async Task EnsureDemoBrandingAndSettingsAsync(DateTime utcNow, CancellationToken ct)
    {
        var authorityName = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == "Authority.NameAr", ct);
        if (authorityName is not null && (authorityName.Value.Contains("تراسل المؤسسية") || authorityName.Value.Contains("الجهة الحكومية")))
        {
            authorityName.UpdateValue(Domain.Entities.Config.OfficialBrandingDefaults.AuthorityNameAr, utcNow, Guid.Empty);
        }

        var branding = await _db.AuthorityBrandings.FirstOrDefaultAsync(b => b.Code == "DEFAULT", ct);
        if (branding is not null && (branding.AuthorityNameAr.Contains("تراسل المؤسسية") || branding.AuthorityNameAr.Contains("الجهة الحكومية")))
        {
            branding.ResetToDefaults(utcNow, Guid.Empty);
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureOperationalRolesAsync(DateTime utcNow, Guid? actorUserId, CancellationToken ct)
    {
        var starterRoles = new[]
        {
            new RoleTemplate(RoleCodes.ExecutiveLeadership, "قيادة عليا", "الإشراف الكامل على كافة المراسلات والإحالات ومؤشرات الأداء على مستوى الجهة.", RlsScopeLevel.AuthorityWide, SecrecyLevel.TopSecret, false, false, utcNow, actorUserId),
            new RoleTemplate(RoleCodes.DepartmentManager, "مدير إدارة", "إدارة مراسلات وإحالات الإدارة والأقسام التابعة لها واعتماد المعاملات.", RlsScopeLevel.DepartmentAndChildren, SecrecyLevel.Secret, false, false, utcNow, actorUserId),
            new RoleTemplate(RoleCodes.RegistryClerk, "موظف قيد", "قيد المعاملات الواردة والصادرة والداخلية وتجهيز مرفقات المسح الضوئي.", RlsScopeLevel.Department, SecrecyLevel.Restricted, false, false, utcNow, actorUserId),
            new RoleTemplate(RoleCodes.Archivist, "أمين أرشيف", "إدارة الصناديق الأرشيفية والحفظ الفعلي والاسترجاع وتقارير الإتلاف.", RlsScopeLevel.AuthorityWide, SecrecyLevel.Secret, false, false, utcNow, actorUserId),
            new RoleTemplate(RoleCodes.AuditReviewer, "مراقب تدقيق", "الاطلاع على السجلات والمسار الزمني والتقارير لأغراض الرقابة والتدقيق.", RlsScopeLevel.AuthorityWide, SecrecyLevel.Secret, false, false, utcNow, actorUserId)
        };

        var existingCodes = (await _db.RoleTemplates.Select(r => r.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedRoles = starterRoles.Where(r => !existingCodes.Contains(r.Code)).ToList();
        if (addedRoles.Count == 0)
        {
            return;
        }

        _db.RoleTemplates.AddRange(addedRoles);
        await _db.SaveChangesAsync(ct);

        var allPermissions = await _db.Permissions.AsNoTracking().ToListAsync(ct);
        var rolePermissions = new List<RolePermission>();

        foreach (var role in addedRoles)
        {
            foreach (var perm in allPermissions)
            {
                var granted = role.Code switch
                {
                    RoleCodes.ExecutiveLeadership => true,
                    RoleCodes.DepartmentManager => perm.Action != PermissionAction.Delete,
                    RoleCodes.Archivist => perm.Action == PermissionAction.Read || perm.Tab == PermissionTab.Archive || (perm.Tab == PermissionTab.Reports && perm.Action == PermissionAction.Export),
                    RoleCodes.RegistryClerk => perm.Action == PermissionAction.Read || ((perm.Tab == PermissionTab.Inbox || perm.Tab == PermissionTab.DraftsAndReply) && perm.Action is PermissionAction.Create or PermissionAction.Edit) || (perm.Tab == PermissionTab.Reports && perm.Action == PermissionAction.Export),
                    RoleCodes.AuditReviewer => perm.Action is PermissionAction.Read or PermissionAction.Export,
                    _ => false
                };

                rolePermissions.Add(new RolePermission(role.Id, perm.Id, granted));
            }
        }

        _db.RolePermissions.AddRange(rolePermissions);
        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureStarterConfigTemplatesAsync(DateTime utcNow, Guid? actorUserId, CancellationToken ct)
    {
        if (!await _db.HijriAdjustmentRules.AnyAsync(ct))
        {
            var activeYear = await _db.FiscalHijriYears
                .Where(y => y.IsActive && !y.IsClosed)
                .Select(y => y.HijriYear)
                .FirstOrDefaultAsync(ct);
            var targetYr = activeYear > 0 ? activeYear : (short)1448;
            for (byte month = 1; month <= 12; month++)
            {
                _db.HijriAdjustmentRules.Add(new HijriAdjustmentRule(targetYr, month, 0, $"اعتماد التقويم الهجري الأساسي لبداية العام {targetYr} هـ", utcNow, actorUserId));
            }
            await _db.SaveChangesAsync(ct);
        }

        if (!await _db.SlaPolicies.AnyAsync(ct))
        {
            _db.SlaPolicies.AddRange(
                new SlaPolicy(PriorityLevel.Normal, null, 5, 75, 6, 8, utcNow, actorUserId),
                new SlaPolicy(PriorityLevel.Important, null, 3, 75, 4, 6, utcNow, actorUserId),
                new SlaPolicy(PriorityLevel.Urgent, null, 2, 70, 2, 3, utcNow, actorUserId),
                new SlaPolicy(PriorityLevel.VeryUrgent, null, 1, 50, 1, 2, utcNow, actorUserId)
            );
            await _db.SaveChangesAsync(ct);
        }

        if (!await _db.ReferenceLookupItems.AnyAsync(ct))
        {
            var lookups = new List<ReferenceLookupItem>
            {
                new("DocumentType", "LETTER", "خطاب", 1, utcNow, actorUserId),
                new("DocumentType", "CIRCULAR", "تعميم", 2, utcNow, actorUserId),
                new("DocumentType", "MEMO", "مذكرة", 3, utcNow, actorUserId),
                new("DocumentType", "DECISION", "قرار", 4, utcNow, actorUserId),
                new("DocumentType", "REPORT", "تقرير", 5, utcNow, actorUserId),
                new("Classification", "ADMIN_CORR", "معاملة إدارية", 1, utcNow, actorUserId),
                new("Classification", "OFFICIAL_MEMO", "مذكرة رسمية", 2, utcNow, actorUserId),
                new("Classification", "CONTRACT_DOC", "عقد / وثيقة", 3, utcNow, actorUserId),
                new("Classification", "COMPLAINT", "شكوى / تظلم", 4, utcNow, actorUserId),
                new("Classification", "CIRCULAR_ITEM", "تعميم", 5, utcNow, actorUserId),
                new("SourceType", "EXTERNAL", "جهة خارجية", 1, utcNow, actorUserId),
                new("SourceType", "INTERNAL", "داخلي بين الإدارات", 2, utcNow, actorUserId),
                new("SourceType", "CITIZEN", "مواطن / مستفيد", 3, utcNow, actorUserId),
                new("LockReason", "FINAL_REVIEW", "قيد المراجعة النهائية", 1, utcNow, actorUserId),
                new("LockReason", "EXEC_SIGN", "بانتظار توقيع رئيس الجهة", 2, utcNow, actorUserId),
                new("LockReason", "LEGAL_AUDIT", "مراجعة الشؤون القانونية", 3, utcNow, actorUserId),
                new("Governorate", "REG-C", "المنطقة الوسطى", 1, utcNow, actorUserId),
                new("Governorate", "REG-E", "المنطقة الشرقية", 2, utcNow, actorUserId),
                new("Governorate", "REG-W", "المنطقة الغربية", 3, utcNow, actorUserId),
                new("Governorate", "REG-N", "المنطقة الشمالية", 4, utcNow, actorUserId),
                new("Governorate", "REG-S", "المنطقة الجنوبية", 5, utcNow, actorUserId)
            };
            _db.ReferenceLookupItems.AddRange(lookups);
            await _db.SaveChangesAsync(ct);
        }

        if (!await _db.BarcodeLabelTemplates.AnyAsync(ct))
        {
            _db.BarcodeLabelTemplates.AddRange(
                new BarcodeLabelTemplate(
                    "LBL-50X25",
                    "ملصق حراري قياسي 50×25 مم (203 DPI)",
                    50, 25, 203,
                    "^XA^CI28^PW400^LL200^FO20,18^A0N,22,22^FD{{RegistryNumber}}^FS^FO20,46^BY2,2,45^BCN,45,Y,N,N^FD{{RegistryNumber}}^FS^FO290,18^BQN,2,3^FDQA,{{QrPayload}}^FS^FO20,125^A0N,18,18^FD{{HijriDate}} | {{Secrecy}}^FS^XZ",
                    true, utcNow, actorUserId),
                new BarcodeLabelTemplate(
                    "LBL-70X35",
                    "ملصق حراري عريض 70×35 مم (203 DPI)",
                    70, 35, 203,
                    "^XA^CI28^PW560^LL280^FO24,20^A0N,26,26^FD{{AuthorityShort}} - {{RegistryNumber}}^FS^FO24,55^A0N,20,20^FD{{SubjectShort}}^FS^FO24,90^BY2,2,60^BCN,60,Y,N,N^FD{{RegistryNumber}}^FS^FO410,60^BQN,2,4^FDQA,{{QrPayload}}^FS^FO24,180^A0N,20,20^FD{{Department}} | {{HijriDate}}^FS^XZ",
                    false, utcNow, actorUserId)
            );
            await _db.SaveChangesAsync(ct);
        }

        if (!await _db.LetterTemplates.AnyAsync(ct))
        {
            _db.LetterTemplates.AddRange(
                new LetterTemplate("TPL-OUT-OFF", "قالب الخطاب الرسمي الصادر", "صادر رسمي", "الأخ/ {{RecipientTitle}} المحترم\nتحية طيبة وبعد،،،\nبالإشارة إلى الموضوع أعلاه ({{Subject}})، نفيدكم بأنه...", "وتقبلوا خالص التحية والتقدير،،،\nالإدارة العامة", utcNow, actorUserId),
                new LetterTemplate("TPL-MEM-INT", "قالب المذكرة الداخلية", "مذكرة داخلية", "السيد/ {{TargetDepartment}} المحترم\nالسلام عليكم ورحمة الله وبركاته،،،\nيُحال إليكم موضوع ({{Subject}}) للاطلاع والإفادة بالرأي...", "مع التقدير،،،", utcNow, actorUserId),
                new LetterTemplate("TPL-CIR-GEN", "قالب التعميم الإداري", "تعميم", "تعميم رقم ({{RegistryNumber}})\nإلى كافة الإدارات العامة وفروع الجهة المحترمين\nبناءً على متطلبات العمل بشأن ({{Subject}})...", "يُعمل بهذا التعميم من تاريخ صدوره.", utcNow, actorUserId)
            );
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureDemoOrganizationAndUsersAsync(DateTime utcNow, CancellationToken ct)
    {
        if (await _db.Departments.AnyAsync(ct))
        {
            return;
        }

        var depSpecs = new[]
        {
            ("DEP-CHAIR", "مكتب رئيس الجهة", 1, new[] { ("SEC-CHAIR-01", "سكرتارية مكتب الرئيس"), ("SEC-CHAIR-02", "متابعة قرارات القيادة") }),
            ("DEP-IT", "الإدارة العامة لتقنية المعلومات", 2, new[] { ("SEC-IT-01", "أمن المعلومات والشبكات"), ("SEC-IT-02", "الدعم الفني والتشغيل") }),
            ("DEP-ADM", "الإدارة العامة للشؤون الإدارية", 3, new[] { ("SEC-ADM-01", "شؤون الديوان والمحفوظات"), ("SEC-ADM-02", "الخدمات الإدارية") }),
            ("DEP-FIN", "الإدارة العامة للشؤون المالية", 4, new[] { ("SEC-FIN-01", "الحسابات والموازنة"), ("SEC-FIN-02", "المشتريات والمخازن") }),
            ("DEP-LEG", "الإدارة العامة للشؤون القانونية", 5, new[] { ("SEC-LEG-01", "الاستشارات والعقود"), ("SEC-LEG-02", "القضايا واللوائح") }),
            ("DEP-EST", "الإدارة العامة للعمليات والتوثيق", 6, new[] { ("SEC-EST-01", "إدارة العمليات والمتابعة"), ("SEC-EST-02", "التوثيق وضبط الجودة") }),
            ("DEP-HR", "الإدارة العامة للموارد البشرية", 7, new[] { ("SEC-HR-01", "شؤون الموظفين"), ("SEC-HR-02", "التدريب والتأهيل") }),
            ("DEP-PLN", "الإدارة العامة للتخطيط والمتابعة", 8, new[] { ("SEC-PLN-01", "الإحصاء والتقارير"), ("SEC-PLN-02", "متابعة الأداء والجودة") })
        };

        var deptMap = new Dictionary<string, Department>();
        var sectionMap = new Dictionary<string, Section>();

        foreach (var (code, name, order, _) in depSpecs)
        {
            var dept = new Department(code, name, null, order, utcNow);
            deptMap[code] = dept;
            _db.Departments.Add(dept);
        }
        await _db.SaveChangesAsync(ct);

        foreach (var (code, _, _, sections) in depSpecs)
        {
            var dept = deptMap[code];
            var secOrder = 1;
            foreach (var (secCode, secName) in sections)
            {
                var section = new Section(dept.Id, secCode, secName, secOrder++, utcNow);
                sectionMap[secCode] = section;
                _db.Sections.Add(section);
            }
        }
        await _db.SaveChangesAsync(ct);

        var rolesByCode = await _db.RoleTemplates.ToDictionaryAsync(r => r.Code, ct);
        var defaultPwd = _configuration["Seed:BootstrapPassword"] ?? "Tarasol@Demo2026!";

        var userSpecs = new[]
        {
            ("EMP-0001", "أحمد محمد العلي", "مدير نظام أول — أمن المعلومات", "DEP-IT", "SEC-IT-01", "0500001001", "admin1@tarasol.local", "admin.sys1", RoleCodes.ItSystemAdmin, RlsScopeLevel.AuthorityWide, SecrecyLevel.TopSecret, true, false, true),
            ("EMP-0002", "خالد سعيد المنصور", "مسؤول نظام احتياطي — التشغيل", "DEP-IT", "SEC-IT-02", "0500001002", "admin2@tarasol.local", "admin.sys2", RoleCodes.ItSystemAdmin, RlsScopeLevel.AuthorityWide, SecrecyLevel.TopSecret, true, false, true),
            ("EMP-0003", "سالم عبدالله الحسن", "رئيس الجهة", "DEP-CHAIR", "SEC-CHAIR-01", "0500001003", "chairman@tarasol.local", "chairman", RoleCodes.ExecutiveLeadership, RlsScopeLevel.AuthorityWide, SecrecyLevel.TopSecret, false, false, false),
            ("EMP-0004", "عبدالرحمن ناصر الكريم", "مدير عام الشؤون الإدارية", "DEP-ADM", "SEC-ADM-01", "0500001004", "admin.mgr@tarasol.local", "mgr.admin", RoleCodes.DepartmentManager, RlsScopeLevel.DepartmentAndChildren, SecrecyLevel.Secret, false, false, false),
            ("EMP-0005", "مازن علي السالم", "أخصائي قيد الصادر والوارد", "DEP-ADM", "SEC-ADM-01", "0500001005", "clerk1@tarasol.local", "clerk.inbox", RoleCodes.RegistryClerk, RlsScopeLevel.Department, SecrecyLevel.Restricted, false, false, false),
            ("EMP-0006", "فاطمة حسن النوري", "أمينة الأرشيف المركزي", "DEP-ADM", "SEC-ADM-02", "0500001006", "archive@tarasol.local", "archivist.main", RoleCodes.Archivist, RlsScopeLevel.AuthorityWide, SecrecyLevel.Secret, false, false, false),
            ("EMP-0007", "سمير إبراهيم الخالد", "مدير عام الشؤون القانونية", "DEP-LEG", "SEC-LEG-01", "0500001007", "legal.mgr@tarasol.local", "mgr.legal", RoleCodes.DepartmentManager, RlsScopeLevel.DepartmentAndChildren, SecrecyLevel.Secret, false, false, false),
            ("EMP-0008", "نادية عمر الفهد", "مراجع التخطيط والرقابة الداخلية", "DEP-PLN", "SEC-PLN-02", "0500001008", "audit@tarasol.local", "audit.officer", RoleCodes.AuditReviewer, RlsScopeLevel.AuthorityWide, SecrecyLevel.Secret, false, false, true)
        };

        var years = new short[] { 1446, 1447, 1448 };

        foreach (var spec in userSpecs)
        {
            var dept = deptMap[spec.Item4];
            var sec = sectionMap[spec.Item5];
            var emp = new Employee(spec.Item1, spec.Item2, spec.Item3, dept.Id, sec.Id, spec.Item6, spec.Item7, utcNow);
            _db.Employees.Add(emp);
            await _db.SaveChangesAsync(ct);

            var (hash, salt) = _passwordHasher.HashPassword(defaultPwd);
            var role = rolesByCode[spec.Item9];
            var user = new User(emp.Id, spec.Item8, hash, salt, role.Id, spec.Item10, spec.Item11, spec.Item12, spec.Item13, spec.Item14, utcNow);
            _db.Users.Add(user);
            await _db.SaveChangesAsync(ct);

            _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));
            foreach (var yr in years)
            {
                _db.UserYearAccess.Add(new UserYearAccess(user.Id, yr, true, yr == 1448 && !spec.Item14, utcNow));
            }
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureDemoHolidaysAsync(DateTime utcNow, CancellationToken ct)
    {
        if (await _db.OfficialHolidays.AnyAsync(ct))
        {
            return;
        }

        _db.OfficialHolidays.AddRange(
            new OfficialHoliday("رأس السنة الهجرية 1448 هـ", new DateOnly(2026, 6, 16), "1448-01-01", 1448, true, "عطلة رسمية", utcNow),
            new OfficialHoliday("إجازة رسمية سنوية (1)", new DateOnly(2026, 9, 26), "1448-04-14", 1448, true, "مناسبة رسمية", utcNow),
            new OfficialHoliday("إجازة رسمية سنوية (2)", new DateOnly(2026, 10, 14), "1448-05-03", 1448, true, "مناسبة رسمية", utcNow),
            new OfficialHoliday("رأس السنة الميلادية", new DateOnly(2027, 1, 1), "1448-07-23", 1448, true, "عطلة رسمية", utcNow),
            new OfficialHoliday("عيد الفطر المبارك — اليوم الأول", new DateOnly(2027, 3, 10), "1448-10-01", 1448, true, "عطلة رسمية", utcNow),
            new OfficialHoliday("عيد العمال العالمي", new DateOnly(2027, 5, 1), "1448-11-24", 1448, true, "عطلة رسمية", utcNow)
        );
        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureDemoExternalEntitiesAsync(DateTime utcNow, CancellationToken ct)
    {
        if (await _db.ExternalEntities.AnyAsync(ct))
        {
            return;
        }

        _db.ExternalEntities.AddRange(
            new ExternalEntity("EXT-ORG-01", "الجهة الخارجية (أ) — الشؤون الإدارية", "مؤسسة", "المنطقة الوسطى", "01-000100", "office1@example.local", "العنوان الرئيسي — المبنى 1", utcNow),
            new ExternalEntity("EXT-ORG-02", "هيئة التنظيم والمتابعة", "هيئة", "المنطقة الوسطى", "01-000200", "diwan@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-ORG-03", "إدارة الخدمات المركزية", "هيئة", "المنطقة الوسطى", "01-000300", "central@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-ORG-04", "جهاز الرقابة والتدقيق", "هيئة", "المنطقة الوسطى", "01-000400", "audit@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-ORG-05", "الجهة القانونية الخارجية", "هيئة", "المنطقة الوسطى", "01-000500", "legal@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-BR-E", "فرع المنطقة الشرقية", "فرع", "المنطقة الشرقية", "02-000100", "east@example.local", "المنطقة الشرقية", utcNow),
            new ExternalEntity("EXT-BR-W", "فرع المنطقة الغربية", "فرع", "المنطقة الغربية", "03-000100", "west@example.local", "المنطقة الغربية", utcNow),
            new ExternalEntity("EXT-BR-N", "فرع المنطقة الشمالية", "فرع", "المنطقة الشمالية", "04-000100", "north@example.local", "المنطقة الشمالية", utcNow),
            new ExternalEntity("EXT-BR-S", "فرع المنطقة الجنوبية", "فرع", "المنطقة الجنوبية", "05-000100", "south@example.local", "المنطقة الجنوبية", utcNow),
            new ExternalEntity("EXT-SVC-01", "المؤسسة العامة للخدمات", "مؤسسة", "المنطقة الوسطى", "01-000600", "info@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-SVC-02", "هيئة المعايير والمواصفات", "هيئة", "المنطقة الوسطى", "01-000700", "standards@example.local", "المنطقة الوسطى", utcNow),
            new ExternalEntity("EXT-SVC-03", "المركز الوطني للمعلومات", "مؤسسة", "المنطقة الوسطى", "01-000800", "info-center@example.local", "المنطقة الوسطى", utcNow)
        );
        await _db.SaveChangesAsync(ct);
    }
}
