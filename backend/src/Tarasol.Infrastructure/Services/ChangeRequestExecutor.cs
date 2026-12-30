using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Services;

public interface IChangeRequestExecutor
{
    Task ExecuteAndApproveAsync(Guid changeRequestId, string? reviewNotesAr, CancellationToken cancellationToken = default);
}

public sealed class ChangeRequestExecutor : IChangeRequestExecutor
{
    private readonly TarasolDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IServerClock _clock;
    private readonly IPasswordHasher _passwordHasher;
    private readonly INotificationBroadcaster _broadcaster;

    public ChangeRequestExecutor(
        TarasolDbContext db,
        ICurrentUserService currentUser,
        IServerClock clock,
        IPasswordHasher passwordHasher,
        INotificationBroadcaster broadcaster)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _passwordHasher = passwordHasher;
        _broadcaster = broadcaster;
    }

    public async Task ExecuteAndApproveAsync(Guid changeRequestId, string? reviewNotesAr, CancellationToken cancellationToken = default)
    {
        var reviewerUserId = _currentUser.UserId ?? Guid.Empty;
        var utcNow = _clock.UtcNow.UtcDateTime;
        var revokedUserIds = new List<Guid>();

        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

            var item = await _db.GovernanceChangeRequests
                .FirstOrDefaultAsync(c => c.Id == changeRequestId, cancellationToken)
                ?? throw new NotFoundException(nameof(GovernanceChangeRequest), changeRequestId);

            // Enforce BR-MAKER-CHECKER and Pending state before mutating target state.
            item.Approve(reviewerUserId, reviewNotesAr, utcNow);

            using var doc = ParsePayload(item.PayloadJson);
            var root = doc.RootElement;

            switch (item.RequestType)
            {
                case ChangeRequestType.UserCreate:
                    await ExecuteUserCreateAsync(root, utcNow, reviewerUserId, cancellationToken);
                    break;

                case ChangeRequestType.UserUpdate:
                case ChangeRequestType.UserRoleChange:
                    await ExecuteUserUpdateAsync(item, root, utcNow, reviewerUserId, revokedUserIds, cancellationToken);
                    break;

                case ChangeRequestType.UserDeactivate:
                    await ExecuteUserDeactivateAsync(item, root, utcNow, reviewerUserId, revokedUserIds, cancellationToken);
                    break;

                case ChangeRequestType.PermissionOverride:
                    await ExecutePermissionOverrideAsync(item, root, utcNow, reviewerUserId, cancellationToken);
                    break;

                case ChangeRequestType.OrgUnitChange:
                    await ExecuteOrgUnitChangeAsync(item, root, utcNow, reviewerUserId, cancellationToken);
                    break;

                case ChangeRequestType.SystemConfigChange:
                    await ExecuteSystemConfigChangeAsync(item, root, utcNow, reviewerUserId, cancellationToken);
                    break;

                case ChangeRequestType.EmergencyBreakGlass:
                    await ExecuteBreakGlassAsync(item, root, utcNow, reviewerUserId, revokedUserIds, cancellationToken);
                    break;

                default:
                    throw new DomainRuleException("BR-CHANGE-REQ-TYPE", $"نوع طلب التغيير ({item.RequestType}) غير مدعوم للتنفيذ.");
            }

            _db.AuditLogs.Add(new AuditLog(
                utcNow,
                reviewerUserId,
                _currentUser.Username,
                _currentUser.SessionId,
                null,
                "ApproveAndExecute",
                nameof(GovernanceChangeRequest),
                item.Id.ToString(),
                string.IsNullOrWhiteSpace(item.PreviousSnapshotJson) ? null : Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(item.PreviousSnapshotJson),
                Persistence.AuditSaveChangesInterceptor.RedactSensitiveJson(item.PayloadJson),
                summaryAr: $"اعتماد وتنفيذ طلب التغيير {item.RequestNumber} ({item.RequestType})"));

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });

        foreach (var uid in revokedUserIds.Distinct())
        {
            await _broadcaster.BroadcastToUserAsync(
                uid,
                "SessionRevoked",
                new { reason = "تم تنفيذ طلب تغيير معتمد يؤثر على حالة أو صلاحيات الحساب — يرجى إعادة تسجيل الدخول" },
                cancellationToken);
        }
    }

    private async Task ExecuteUserCreateAsync(JsonElement root, DateTime utcNow, Guid actorId, CancellationToken ct)
    {
        var username = GetRequiredString(root, "username");
        var fullNameAr = GetString(root, "fullNameAr") ?? username;
        var empNum = GetString(root, "employeeNumber") ?? $"EMP-{utcNow:yyMMddHHmm}";
        var jobTitle = GetString(root, "jobTitleAr") ?? "موظف إداري";
        var deptId = GetGuid(root, "departmentId")
            ?? await _db.Departments.Select(d => d.Id).FirstAsync(ct);
        var sectionId = GetGuid(root, "sectionId");

        RoleTemplate? role = null;
        if (GetGuid(root, "roleTemplateId") is { } roleId)
        {
            role = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == roleId, ct);
        }
        if (role is null && GetString(root, "roleCode") is { } roleCode)
        {
            role = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Code == roleCode, ct);
        }
        if (role is null)
        {
            throw new NotFoundException(nameof(RoleTemplate), GetString(root, "roleTemplateId") ?? "RoleTemplate");
        }

        string hash;
        byte[] salt;
        var preHashed = GetString(root, "passwordHash");
        var preSaltB64 = GetString(root, "passwordSaltBase64");
        if (!string.IsNullOrWhiteSpace(preHashed) && !string.IsNullOrWhiteSpace(preSaltB64))
        {
            hash = preHashed;
            salt = Convert.FromBase64String(preSaltB64);
        }
        else
        {
            var initialPassword = GetString(root, "initialPassword")
                ?? GetString(root, "password")
                ?? throw new DomainRuleException("BR-CHANGE-REQ-PWD", "يجب تحديد كلمة مرور مبدئية مطابقة للسياسة عند إنشاء حساب عبر طلب تغيير.");
            PasswordComplexityPolicy.EnsureValid(initialPassword, PasswordComplexityPolicy.DefaultMinLength);
            (hash, salt) = _passwordHasher.HashPassword(initialPassword);
        }

        var rls = (RlsScopeLevel)(GetInt(root, "rlsScopeLevel") ?? (int)role.DefaultRlsScopeLevel);
        var clearance = (SecrecyLevel)(GetInt(root, "maxClearanceLevel") ?? (int)role.DefaultMaxClearance);
        var isAdminApp = GetBool(root, "isAdminAppAllowed") ?? role.IsAdminAppRole;
        var exclude = GetBool(root, "excludeFromInboxes") ?? false;

        var emp = new Employee(empNum, fullNameAr, jobTitle, deptId, sectionId, GetString(root, "phone"), GetString(root, "email"), utcNow, actorId);
        _db.Employees.Add(emp);
        await _db.SaveChangesAsync(ct);

        var user = new User(emp.Id, username, hash, salt, role.Id, rls, clearance, isAdminApp, mustChangePassword: true, exclude, utcNow, actorId);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));
        var activeYear = await _db.FiscalHijriYears
            .Where(y => y.IsActive && !y.IsClosed)
            .Select(y => y.HijriYear)
            .FirstOrDefaultAsync(ct);
        var targetYear = activeYear > 0 ? activeYear : (short)1448;
        _db.UserYearAccess.Add(new UserYearAccess(user.Id, targetYear, true, !exclude, utcNow));
    }

    private async Task ExecuteUserUpdateAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        List<Guid> revokedUserIds,
        CancellationToken ct)
    {
        var userId = GetGuid(root, "userId") ?? ParseGuidOrNull(item.TargetEntityId)
            ?? throw new DomainRuleException("BR-CHANGE-REQ-TARGET", "معرّف المستخدم المستهدف مفقود في طلب التغيير.");

        var user = await _db.Users.Include(u => u.RoleTemplate).FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(User), userId);

        var newRole = user.RoleTemplate;
        if (GetGuid(root, "roleTemplateId") is { } roleId)
        {
            newRole = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Id == roleId, ct)
                ?? throw new NotFoundException(nameof(RoleTemplate), roleId);
        }
        else if (GetString(root, "roleCode") is { } roleCode)
        {
            newRole = await _db.RoleTemplates.FirstOrDefaultAsync(r => r.Code == roleCode, ct)
                ?? throw new NotFoundException(nameof(RoleTemplate), roleCode);
        }

        var newRls = (RlsScopeLevel)(GetInt(root, "rlsScopeLevel") ?? (int)user.RlsScopeLevel);
        var newClearance = (SecrecyLevel)(GetInt(root, "maxClearanceLevel") ?? (int)user.MaxClearanceLevel);
        var newIsAdminApp = GetBool(root, "isAdminAppAllowed") ?? user.IsAdminAppAllowed;
        var newIsActive = GetBool(root, "isActive") ?? user.IsActive;
        var newExclude = GetBool(root, "excludeFromInboxes") ?? user.ExcludeFromInboxes;

        var otherActiveItAdmins = await _db.Users.CountAsync(u =>
            u.Id != user.Id && u.IsActive && u.IsAdminAppAllowed && u.RoleTemplate.Code == RoleCodes.ItSystemAdmin, ct);

        OrgSafeguardPolicy.EnsureCanModifyAdminStatus(user, user.RoleTemplate.Code, newRole.Code, newIsActive, newIsAdminApp, otherActiveItAdmins);

        var accessChanged = !newIsActive ||
            newRole.Id != user.RoleTemplateId ||
            newRls != user.RlsScopeLevel ||
            newClearance != user.MaxClearanceLevel ||
            newIsAdminApp != user.IsAdminAppAllowed;

        user.UpdateAccessPolicy(newRole.Id, newRls, newClearance, newIsAdminApp, newIsActive, newExclude, utcNow, actorId);

        if (accessChanged)
        {
            var sessions = await _db.UserSessions.Where(s => s.UserId == user.Id && !s.IsRevoked).ToListAsync(ct);
            foreach (var s in sessions)
            {
                s.Revoke("تنفيذ طلب تغيير معتمد لصلاحيات أو حالة الحساب", utcNow);
            }
            revokedUserIds.Add(user.Id);
        }
    }

    private async Task ExecuteUserDeactivateAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        List<Guid> revokedUserIds,
        CancellationToken ct)
    {
        var userId = GetGuid(root, "userId") ?? ParseGuidOrNull(item.TargetEntityId)
            ?? throw new DomainRuleException("BR-CHANGE-REQ-TARGET", "معرّف المستخدم المراد تعطيله مفقود.");

        var user = await _db.Users.Include(u => u.RoleTemplate).FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(User), userId);

        var otherActiveItAdmins = await _db.Users.CountAsync(u =>
            u.Id != user.Id && u.IsActive && u.IsAdminAppAllowed && u.RoleTemplate.Code == RoleCodes.ItSystemAdmin, ct);

        OrgSafeguardPolicy.EnsureCanModifyAdminStatus(user, user.RoleTemplate.Code, user.RoleTemplate.Code, false, user.IsAdminAppAllowed, otherActiveItAdmins);

        user.UpdateAccessPolicy(user.RoleTemplateId, user.RlsScopeLevel, user.MaxClearanceLevel, user.IsAdminAppAllowed, false, user.ExcludeFromInboxes, utcNow, actorId);
        var sessions = await _db.UserSessions.Where(s => s.UserId == user.Id && !s.IsRevoked).ToListAsync(ct);
        foreach (var s in sessions)
        {
            s.Revoke("تعطيل الحساب عبر طلب تغيير معتمد", utcNow);
        }
        revokedUserIds.Add(user.Id);
    }

    private async Task ExecutePermissionOverrideAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        CancellationToken ct)
    {
        var userId = GetGuid(root, "userId") ?? ParseGuidOrNull(item.TargetEntityId)
            ?? throw new DomainRuleException("BR-CHANGE-REQ-TARGET", "معرّف المستخدم مفقود لطلب تخصيص الصلاحية.");

        Permission? perm = null;
        if (GetGuid(root, "permissionId") is { } permId)
        {
            perm = await _db.Permissions.FirstOrDefaultAsync(p => p.Id == permId, ct);
        }
        else if (GetString(root, "permissionCode") is { } permCode)
        {
            perm = await _db.Permissions.FirstOrDefaultAsync(p => p.Code == permCode, ct);
        }
        if (perm is null)
        {
            throw new NotFoundException(nameof(Permission), GetString(root, "permissionId") ?? "Permission");
        }

        var isGranted = GetBool(root, "isGranted") ?? true;
        var reasonAr = GetString(root, "reasonAr") ?? item.JustificationAr;
        DateTime? expiresAtUtc = null;
        if (TryGetPropertyIgnoreCase(root, "expiresAtUtc", out var expEl) && expEl.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(expEl.GetString(), out var expDto))
        {
            expiresAtUtc = expDto.UtcDateTime;
        }

        var existing = await _db.UserPermissionOverrides
            .FirstOrDefaultAsync(o => o.UserId == userId && o.PermissionId == perm.Id, ct);
        if (existing is not null)
        {
            existing.SoftDelete(utcNow, actorId);
        }

        _db.UserPermissionOverrides.Add(new UserPermissionOverride(userId, perm.Id, isGranted, reasonAr, actorId, utcNow, expiresAtUtc));
    }

    private async Task ExecuteOrgUnitChangeAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        CancellationToken ct)
    {
        var unitKind = GetString(root, "unitType") ?? item.TargetEntityName;
        var isSection = string.Equals(unitKind, "Section", StringComparison.OrdinalIgnoreCase);

        if (isSection)
        {
            var secId = GetGuid(root, "sectionId") ?? ParseGuidOrNull(item.TargetEntityId);
            if (secId.HasValue)
            {
                var sec = await _db.Sections.FirstOrDefaultAsync(s => s.Id == secId.Value, ct)
                    ?? throw new NotFoundException(nameof(Section), secId.Value);
                var nextSecActive = GetBool(root, "isActive") ?? sec.IsActive;
                if (sec.IsActive && !nextSecActive)
                {
                    var empCount = await _db.Employees.CountAsync(e => e.SectionId == sec.Id && e.IsActive, ct);
                    var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerSectionId == sec.Id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, ct);
                    OrgSafeguardPolicy.EnsureCanDeactivateSection(empCount, openCorrCount);
                }

                sec.UpdateDetails(
                    GetString(root, "nameAr") ?? sec.NameAr,
                    GetGuid(root, "headEmployeeId") ?? sec.HeadEmployeeId,
                    GetInt(root, "displayOrder") ?? sec.DisplayOrder,
                    nextSecActive,
                    utcNow,
                    actorId);
            }
            else
            {
                var deptId = GetGuid(root, "departmentId")
                    ?? throw new DomainRuleException("BR-ORG-DEPT", "يجب تحديد الإدارة الأم عند إنشاء قسم جديد.");
                var code = GetRequiredString(root, "code");
                var nameAr = GetRequiredString(root, "nameAr");
                _db.Sections.Add(new Section(deptId, code, nameAr, GetInt(root, "displayOrder") ?? 1, utcNow, actorId));
            }
            return;
        }

        var depId = GetGuid(root, "departmentId") ?? ParseGuidOrNull(item.TargetEntityId);
        if (depId.HasValue)
        {
            var dep = await _db.Departments.FirstOrDefaultAsync(d => d.Id == depId.Value, ct)
                ?? throw new NotFoundException(nameof(Department), depId.Value);
            var nextDeptActive = GetBool(root, "isActive") ?? dep.IsActive;
            if (dep.IsActive && !nextDeptActive)
            {
                var childCount = await _db.Departments.CountAsync(d => d.ParentDepartmentId == dep.Id && d.IsActive, ct);
                var empCount = await _db.Employees.CountAsync(e => e.DepartmentId == dep.Id && e.IsActive, ct);
                var openCorrCount = await _db.Correspondences.CountAsync(c => c.OwnerDepartmentId == dep.Id && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed, ct);
                OrgSafeguardPolicy.EnsureCanDeactivateDepartment(childCount, empCount, openCorrCount);
            }

            var nextParentId = TryGetPropertyIgnoreCase(root, "parentDepartmentId", out var pEl)
                ? (pEl.ValueKind == JsonValueKind.Null ? null : GetGuid(root, "parentDepartmentId"))
                : dep.ParentDepartmentId;
            if (nextParentId.HasValue)
            {
                if (nextParentId.Value == dep.Id)
                {
                    throw new DomainRuleException("BR-ORG-CYCLE", "لا يمكن جعل الإدارة أباً لنفسها.");
                }
                var parents = await _db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.ParentDepartmentId, ct);
                Guid? cursor = nextParentId;
                var guard = 0;
                while (cursor.HasValue && guard++ < 64)
                {
                    if (cursor.Value == dep.Id)
                    {
                        throw new DomainRuleException("BR-ORG-CYCLE", "لا يمكن ربط الإدارة بإدارة فرعية تابعة لها.");
                    }
                    parents.TryGetValue(cursor.Value, out cursor);
                }
            }
            var nextMgrId = TryGetPropertyIgnoreCase(root, "managerEmployeeId", out var mEl)
                ? (mEl.ValueKind == JsonValueKind.Null ? null : GetGuid(root, "managerEmployeeId"))
                : dep.ManagerEmployeeId;

            dep.UpdateDetails(
                GetString(root, "nameAr") ?? dep.NameAr,
                nextParentId,
                nextMgrId,
                GetInt(root, "displayOrder") ?? dep.DisplayOrder,
                nextDeptActive,
                utcNow,
                actorId);
        }
        else
        {
            var code = GetRequiredString(root, "code");
            var nameAr = GetRequiredString(root, "nameAr");
            _db.Departments.Add(new Department(code, nameAr, GetGuid(root, "parentDepartmentId"), GetInt(root, "displayOrder") ?? 1, utcNow, actorId));
        }
    }

    private async Task ExecuteSystemConfigChangeAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        CancellationToken ct)
    {
        if (GetInt(root, "hijriYear") is { } reopenYear)
        {
            var fy = await _db.FiscalHijriYears.FirstOrDefaultAsync(y => y.HijriYear == (short)reopenYear, ct)
                ?? throw new NotFoundException(nameof(Domain.Entities.Core.FiscalHijriYear), reopenYear);
            fy.Reopen(utcNow, actorId);
            return;
        }

        if (TryGetPropertyIgnoreCase(root, "items", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in itemsEl.EnumerateArray())
            {
                await UpdateSettingKeyAsync(GetRequiredString(entry, "key"), GetRequiredString(entry, "value"), utcNow, actorId, ct);
            }
            return;
        }

        var key = GetString(root, "key") ?? item.TargetEntityId
            ?? throw new DomainRuleException("BR-CFG-KEY", "مفتاح الإعداد مفقود في طلب تغيير النظام.");
        var val = GetRequiredString(root, "value");
        await UpdateSettingKeyAsync(key, val, utcNow, actorId, ct);
    }

    private async Task UpdateSettingKeyAsync(string key, string val, DateTime utcNow, Guid actorId, CancellationToken ct)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct)
            ?? throw new NotFoundException(nameof(SystemSetting), key);
        setting.UpdateValue(val, utcNow, actorId);
    }

    private async Task ExecuteBreakGlassAsync(
        GovernanceChangeRequest item,
        JsonElement root,
        DateTime utcNow,
        Guid actorId,
        List<Guid> revokedUserIds,
        CancellationToken ct)
    {
        var userId = GetGuid(root, "userId") ?? ParseGuidOrNull(item.TargetEntityId)
            ?? throw new DomainRuleException("BR-BREAKGLASS-TARGET", "يجب تحديد معرّف المستخدم في إجراء الطوارئ Break-Glass.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(User), userId);

        var op = (GetString(root, "action") ?? string.Empty).Trim().ToLowerInvariant();
        if (op == "revokesessions")
        {
            var sessions = await _db.UserSessions.Where(s => s.UserId == user.Id && !s.IsRevoked).ToListAsync(ct);
            foreach (var s in sessions)
            {
                s.Revoke("إجراء طوارئ Break-Glass معتمد", utcNow);
            }
            revokedUserIds.Add(user.Id);
        }
        else if (op == "unlock")
        {
            user.Unlock(utcNow, actorId);
        }
        else
        {
            throw new DomainRuleException("BR-BREAKGLASS-ACTION", $"إجراء الطوارئ ({op}) غير مدعوم.");
        }

        _db.OutboxMessages.Add(new Domain.Entities.Ops.OutboxMessage(
            utcNow,
            "SecurityAlert",
            JsonSerializer.Serialize(new
            {
                BroadcastToItAdmins = true,
                category = "EmergencyBreakGlass",
                userId = user.Id.ToString(),
                action = op,
                message = $"تم تنفيذ إجراء طوارئ ({op}) على الحساب ({user.Username}).",
                occurredAtUtc = utcNow
            })));
    }

    private static JsonDocument ParsePayload(string payloadJson)
    {
        var normalized = string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson;
        return JsonDocument.Parse(normalized);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string? GetString(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out var el)) return null;
        return el.ValueKind == JsonValueKind.String ? el.GetString() : el.ValueKind == JsonValueKind.Number ? el.GetRawText() : null;
    }

    private static string GetRequiredString(JsonElement obj, string name)
        => GetString(obj, name) ?? throw new DomainRuleException("BR-CHANGE-REQ-PAYLOAD", $"الحقل المطلوب ({name}) مفقود في حمولة طلب التغيير.");

    private static Guid? GetGuid(JsonElement obj, string name)
        => ParseGuidOrNull(GetString(obj, name));

    private static Guid? ParseGuidOrNull(string? raw)
        => Guid.TryParse(raw, out var g) ? g : null;

    private static int? GetInt(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out var el)) return null;
        return el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : null;
    }

    private static bool? GetBool(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out var el)) return null;
        return el.ValueKind is JsonValueKind.True or JsonValueKind.False ? el.GetBoolean() : null;
    }
}
