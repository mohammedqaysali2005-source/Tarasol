using FluentAssertions;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Domain.ValueObjects;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class DomainEntitiesCoverageTests
{
    [Fact]
    public void Organization_And_Identity_Entities_Should_Initialize_Normalize_And_Update()
    {
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();

        var dept = new Department("dep-it", "الإدارة العامة لتقنية المعلومات", null, 1, now, actor);
        dept.Code.Should().Be("DEP-IT");
        dept.NameNormalized.Should().Be("الاداره العامه لتقنيه المعلومات");
        dept.SetManager(actor, now.AddMinutes(1), actor);
        dept.UpdateDetails("الإدارة العامة للنظم", null, actor, 2, true, now.AddMinutes(2), actor);
        dept.ChildDepartments.Should().BeEmpty();
        dept.Sections.Should().BeEmpty();
        dept.Employees.Should().BeEmpty();

        var sec = new Section(dept.Id, "sec-01", "قسم الشبكات", 1, now, actor);
        sec.UpdateDetails("قسم الأمن السيبراني", actor, 1, true, now.AddMinutes(1), actor);
        sec.Employees.Should().BeEmpty();

        var emp = new Employee("emp-10", "أحمد محمد", "مهندس نظم", dept.Id, sec.Id, "0500001111", "a@example.local", now, actor);
        emp.UpdateProfile("أحمد محمد العلي", "رئيس قسم", dept.Id, sec.Id, "0500002222", "b@example.local", true, now.AddMinutes(1), actor);

        var role = new RoleTemplate(RoleCodes.RegistryClerk, "موظف قيد", "وصف", RlsScopeLevel.Department, SecrecyLevel.Restricted, false, true, now, actor);
        var perm = new Permission(Guid.NewGuid(), "Inbox.Read", PermissionTab.Inbox, PermissionAction.Read, "عرض", "عرض السجل");
        var rp = new RolePermission(role.Id, perm.Id, false);
        rp.SetGranted(true);
        rp.IsGranted.Should().BeTrue();
        role.RolePermissions.Should().BeEmpty();

        var user = new User(emp.Id, "CLERK.One ", "hash1", [1, 2], role.Id, RlsScopeLevel.Department, SecrecyLevel.Restricted, false, true, false, now, actor);
        user.Username.Should().Be("clerk.one");
        user.RecordSuccessfulLogin(now.AddMinutes(1));
        user.ChangePassword("hash2", [3, 4], false, now.AddMinutes(2), actor);
        user.UpdateAccessPolicy(role.Id, RlsScopeLevel.DepartmentAndChildren, SecrecyLevel.Secret, false, true, false, now.AddMinutes(3), actor);
        user.SoftDelete(now.AddMinutes(4), actor);
        user.IsDeleted.Should().BeTrue();
        user.PasswordHistories.Should().BeEmpty();
        user.PermissionOverrides.Should().BeEmpty();
        user.Sessions.Should().BeEmpty();
        user.YearAccesses.Should().BeEmpty();

        _ = new PasswordHistory(user.Id, "hash1", [1, 2], now);
        _ = new UserPermissionOverride(user.Id, perm.Id, true, "صلاحية مؤقتة", actor, now, now.AddDays(7));
        _ = new UserYearAccess(user.Id, 1448, true, true, now);

        var session = new UserSession(Guid.NewGuid(), user.Id, "jti-1", "rhash-1", now.AddHours(8), "DesktopWpf", "PC-01", "10.0.0.10", "TarasolWPF/1.0", now);
        session.RotateRefreshToken("rhash-2", now.AddHours(16), now.AddMinutes(10));
        session.Touch(now.AddMinutes(15));
        session.Revoke("تسجيل خروج", now.AddMinutes(20));
        session.IsRevoked.Should().BeTrue();
    }

    [Fact]
    public void Core_Audit_Dms_Config_Reports_And_Ops_Entities_Should_Execute_All_Paths()
    {
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();
        var deptId = Guid.NewGuid();

        _ = new AuditLog(now, actor, "admin.sys1", Guid.NewGuid(), "127.0.0.1", "Create", "User", actor.ToString(), null, "{}", "corr-1", "ملخص");
        _ = new LoginLog(now, "admin.sys1", actor, "AdminWeb", "127.0.0.1", "Browser", true, null, Guid.NewGuid());

        var fy = new FiscalHijriYear(1448, "1448 هـ", new DateOnly(2026, 6, 16), null, false, false, now, actor);
        fy.Activate(now.AddMinutes(1), actor);
        fy.Close(new DateOnly(2027, 6, 5), now.AddDays(1), actor);
        fy.IsClosed.Should().BeTrue();

        var ext = new ExternalEntity("ext-1", "الجهة الخارجية (أ)", "مؤسسة", "المنطقة الوسطى", "01-1", "a@example.local", "عنوان", now, actor);
        ext.Update("الجهة الخارجية المعدّلة", "مؤسسة", "المنطقة الشرقية", "02-2", "b@example.local", "عنوان جديد", true, now.AddMinutes(1), actor);

        var corr = new Correspondence(
            "IN-1448-00010", 10, 1448, CorrespondenceDirection.Inbound,
            "خطاب", "خارجي", "الموضوع الأصلي", "ملخص", "وسم",
            ext.Id, "EXT-99", new DateOnly(2026, 6, 16), now, "1448-01-01",
            PriorityLevel.Normal, SecrecyLevel.Public, deptId, null, null, actor,
            now.AddDays(5), "1448-01-06", true);

        corr.UpdateMetadata("الموضوع المحدث", "ملخص جديد", "وسم جديد", "مذكرة", PriorityLevel.Urgent, SecrecyLevel.Restricted, ext.Id, "EXT-100", new DateOnly(2026, 6, 17), true, now, actor);
        corr.MarkDelivered(now, actor);
        corr.SetSignedQrPayload("hmac-payload");
        corr.Routings.Should().BeEmpty();
        corr.Notes.Should().BeEmpty();
        corr.Attachments.Should().BeEmpty();
        corr.ReadReceipts.Should().BeEmpty();
        corr.HistoryEntries.Should().BeEmpty();

        var routing = new CorrespondenceRouting(corr.Id, 1, actor, deptId, Guid.NewGuid(), null, null, true, RoutingActionType.Forward, "للتنفيذ", now, "1448-01-01", now.AddDays(2), "DLV-1");
        routing.MarkReceived(now.AddMinutes(5), actor);
        routing.Escalate(1, now.AddDays(3));
        routing.Complete(now.AddDays(3), actor);
        routing.Status.Should().Be(RoutingStatus.Completed);

        _ = new CorrespondenceNote(corr.Id, actor, deptId, "ملاحظة إدارية", false, true, now);
        _ = new CorrespondenceLink(corr.Id, Guid.NewGuid(), "رد على", "ربط", now, actor);
        _ = new CorrespondenceReadReceipt(corr.Id, actor, now);
        _ = new CorrespondenceHistoryEntry(corr.Id, now, "1448-01-01", actor, "أحمد", "Route", "إحالة للإدارة");

        var box = new ArchiveBox("BOX-01", "صندوق 1448", 1448, deptId, "رف أ-1", "A1", "R1", 100, 10, now, actor);
        box.Records.Should().BeEmpty();
        _ = new CorrespondenceArchiveRecord(corr.Id, box.Id, "FILE-01", now, "1448-01-05", actor, 1458, "حفظ");

        var batch = new StagingBatch("BATCH-01", actor, deptId, "Canon DR-C240", AttachmentScanMode.BatchStaging, now.AddHours(24), now);
        batch.UpdatePageCount(3, now.AddMinutes(1), actor);
        batch.Commit(corr.Id, now.AddMinutes(2), actor);
        batch.Pages.Should().BeEmpty();
        _ = new StagingBatchPage(batch.Id, 1, "staging/1.pdf", "doc.pdf", "application/pdf", 1024, "abc", 300, now);
        _ = new Attachment(Guid.NewGuid(), corr.Id, "doc.pdf", "vault/1448/01/doc.enc", "application/pdf", ".pdf", 2048, "def", "v1", 2, AttachmentScanMode.SinglePage, true, actor, now);

        var setting = new SystemSetting("S.Key", "General", "10", "int", "وصف", false, true, now, actor);
        setting.UpdateValue("20", now.AddMinutes(1), actor);
        var rule = new HijriAdjustmentRule(1448, 1, 1, "بداية الشهر", now, actor);
        rule.UpdateOffset(-1, "تصحيح", now.AddMinutes(1), actor);
        _ = new OfficialHoliday("عيد", new DateOnly(2026, 9, 26), "1448-04-14", 1448, true, null, now, actor);
        _ = new SlaPolicy(PriorityLevel.Normal, CorrespondenceDirection.Inbound, 5, 75, 6, 8, now, actor);
        _ = new ReferenceLookupItem("DocumentType", "MEMO", "مذكرة", 1, now, actor);
        _ = new BarcodeLabelTemplate("LBL-50X25", "50x25", 50, 25, 203, "^XA^XZ", true, now, actor);
        _ = new LetterTemplate("TPL-1", "قالب", "صادر", "نص", "تذييل", now, actor);
        _ = new ReportDefinition("RPT-01", "السجلات", "السجل العام", "وصف", "Reports.Export", true, true, false, false, 1, now, actor);
        _ = new DocumentPrintLog(now, actor, "admin", "RPT-01", corr.Id, PrintType.CoverSheet, "PDF", "WM", "HMAC", 1, "PC");

        var notif = new NotificationItem(actor, corr.Id, "Routing", "إشعار", "وصلت معاملة", "Info", now);
        notif.MarkRead(now.AddMinutes(1));
        notif.IsRead.Should().BeTrue();

        var outbox = new OutboxMessage(now, "CorrespondenceRouted", "{}");
        outbox.RecordFailure("خطأ مؤقت");
        outbox.MarkProcessed(now.AddMinutes(1));
        outbox.ProcessedAtUtc.Should().NotBeNull();

        var backup = new BackupJobLog(now, "Full", "D:\\Backups\\1.bak", actor);
        backup.CompleteSuccess(now.AddMinutes(2), 50000, "sha", true);
        var backupFail = new BackupJobLog(now, "Full", "D:\\Backups\\2.bak", actor);
        backupFail.CompleteFailure(now.AddMinutes(1), "القرص ممتلئ");

        var job = new ScheduledJobRun("SlaEscalationJob", now);
        job.Complete(now.AddSeconds(5), "Succeeded", 4, "تم التصعيد");
    }

    [Fact]
    public void Additional_Rule_Branches_Should_Be_Verified()
    {
        var now = DateTime.UtcNow;
        var actor = Guid.NewGuid();
        var corr = new Correspondence(
            "OUT-1448-00020", 20, 1448, CorrespondenceDirection.Outbound,
            "خطاب", "داخلي", "اختبار القيود", null, null, null, null, null,
            now, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public,
            Guid.NewGuid(), null, null, actor, null, null, false);

        // Deleted correspondence cannot be routed
        corr.SoftDelete(now, actor);
        var deletedRoute = () => CorrespondenceStateMachine.EnsureRoutingAllowed(corr);
        deletedRoute.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-DELETED");

        // Closed correspondence cannot be locked
        var corr2 = new Correspondence(
            "MEM-1448-00021", 21, 1448, CorrespondenceDirection.Internal,
            "مذكرة", "داخلي", "قيد", null, null, null, null, null,
            now, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public,
            Guid.NewGuid(), null, null, actor, null, null, false);
        corr2.TransitionStatus(CorrespondenceStatus.Settled, now, actor);
        corr2.TransitionStatus(CorrespondenceStatus.Closed, now, actor);
        var lockClosed = () => corr2.LockRouting("سبب", now, actor);
        lockClosed.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-STATE-LOCKED");

        var emptyLockReason = () => corr2.LockRouting("", now, actor);
        emptyLockReason.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-LOCK-REASON");

        // Empty routing batch
        var active = new Correspondence(
            "IN-1448-00022", 22, 1448, CorrespondenceDirection.Inbound,
            "خطاب", "خارجي", "اختبار", null, null, null, null, null,
            now, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public,
            Guid.NewGuid(), null, null, actor, null, null, false);
        var emptyBatch = () => CorrespondenceStateMachine.ValidateRoutingBatch(active, []);
        emptyBatch.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-ROUTE-EMPTY");

        // Invalid RegistryNumber year / enum
        var badYear = () => new RegistryNumber(CorrespondenceDirection.Inbound, 1300, 1);
        badYear.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-REG-YEAR");

        var badMonthRule = () => new HijriAdjustmentRule(1448, 13, 0, "شهر خاطئ", now, actor);
        badMonthRule.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-HIJRI-MONTH");

        // Saturday due date adjustment when registered on Thursday weekend -> starts counting from Saturday
        var thursdayUtc = new DateTimeOffset(2026, 6, 18, 9, 0, 0, TimeSpan.Zero); // Thu 12:00 Aden
        var dueFromThu = WorkdayCalculator.ComputeDueDateUtc(thursdayUtc, 0);
        // Next workday is Sat 2026-06-20 14:00 Aden = 11:00 UTC
        dueFromThu.Should().Be(new DateTimeOffset(2026, 6, 20, 11, 0, 0, TimeSpan.Zero));
    }
}
