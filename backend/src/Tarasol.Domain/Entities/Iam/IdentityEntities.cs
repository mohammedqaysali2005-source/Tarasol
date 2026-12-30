using Tarasol.Domain.Common;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Services;

namespace Tarasol.Domain.Entities.Iam;

public class RoleTemplate : AuditableEntity
{
    private readonly List<RolePermission> _rolePermissions = [];

    protected RoleTemplate() { }

    public RoleTemplate(
        string code,
        string nameAr,
        string descriptionAr,
        RlsScopeLevel defaultRlsScopeLevel,
        SecrecyLevel defaultMaxClearance,
        bool isAdminAppRole,
        bool isSystemBuiltIn = true,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Code = code.Trim();
        NameAr = nameAr.Trim();
        DescriptionAr = descriptionAr.Trim();
        DefaultRlsScopeLevel = defaultRlsScopeLevel;
        DefaultMaxClearance = defaultMaxClearance;
        IsAdminAppRole = isAdminAppRole;
        IsSystemBuiltIn = isSystemBuiltIn;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
    public RlsScopeLevel DefaultRlsScopeLevel { get; private set; }
    public SecrecyLevel DefaultMaxClearance { get; private set; }
    public bool IsAdminAppRole { get; private set; }
    public bool IsSystemBuiltIn { get; private set; }

    public IReadOnlyCollection<RolePermission> RolePermissions => _rolePermissions;

    public void Update(
        string nameAr,
        string descriptionAr,
        RlsScopeLevel defaultRlsScopeLevel,
        SecrecyLevel defaultMaxClearance,
        bool isAdminAppRole,
        DateTime utcNow,
        Guid? actorUserId = null)
    {
        NameAr = nameAr.Trim();
        DescriptionAr = descriptionAr.Trim();
        DefaultRlsScopeLevel = defaultRlsScopeLevel;
        DefaultMaxClearance = defaultMaxClearance;
        IsAdminAppRole = isAdminAppRole;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class Permission
{
    protected Permission() { }

    public Permission(Guid id, string code, PermissionTab tab, PermissionAction action, string nameAr, string descriptionAr)
    {
        Id = id;
        Code = code.Trim();
        Tab = tab;
        Action = action;
        NameAr = nameAr.Trim();
        DescriptionAr = descriptionAr.Trim();
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public PermissionTab Tab { get; private set; }
    public PermissionAction Action { get; private set; }
    public string NameAr { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
}

public class RolePermission
{
    protected RolePermission() { }

    public RolePermission(Guid roleTemplateId, Guid permissionId, bool isGranted)
    {
        RoleTemplateId = roleTemplateId;
        PermissionId = permissionId;
        IsGranted = isGranted;
    }

    public Guid RoleTemplateId { get; private set; }
    public Guid PermissionId { get; private set; }
    public bool IsGranted { get; private set; }

    public RoleTemplate RoleTemplate { get; private set; } = null!;
    public Permission Permission { get; private set; } = null!;

    public void SetGranted(bool isGranted) => IsGranted = isGranted;
}

public class User : AuditableEntity
{
    private readonly List<PasswordHistory> _passwordHistories = [];
    private readonly List<UserPermissionOverride> _permissionOverrides = [];
    private readonly List<UserSession> _sessions = [];
    private readonly List<UserYearAccess> _yearAccesses = [];

    protected User() { }

    public User(
        Guid employeeId,
        string username,
        string passwordHash,
        byte[] passwordSalt,
        Guid roleTemplateId,
        RlsScopeLevel rlsScopeLevel,
        SecrecyLevel maxClearanceLevel,
        bool isAdminAppAllowed,
        bool mustChangePassword,
        bool excludeFromInboxes,
        DateTime utcNow,
        Guid? actorUserId = null,
        string? forensicTraceCode = null)
    {
        EmployeeId = employeeId;
        Username = username.Trim().ToLowerInvariant();
        PasswordHash = passwordHash;
        PasswordSalt = passwordSalt;
        RoleTemplateId = roleTemplateId;
        RlsScopeLevel = rlsScopeLevel;
        MaxClearanceLevel = maxClearanceLevel;
        IsAdminAppAllowed = isAdminAppAllowed;
        IsActive = true;
        MustChangePassword = mustChangePassword;
        PasswordChangedAtUtc = utcNow;
        ExcludeFromInboxes = excludeFromInboxes;
        ForensicTraceCode = !string.IsNullOrWhiteSpace(forensicTraceCode)
            ? forensicTraceCode.Trim().ToUpperInvariant()
            : ForensicTraceCodeGenerator.GenerateUnique();
        MarkCreated(utcNow, actorUserId);
    }

    public Guid EmployeeId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public byte[] PasswordSalt { get; private set; } = [];
    public Guid RoleTemplateId { get; private set; }
    public RlsScopeLevel RlsScopeLevel { get; private set; }
    public SecrecyLevel MaxClearanceLevel { get; private set; }
    public bool IsAdminAppAllowed { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool MustChangePassword { get; private set; }
    public DateTime PasswordChangedAtUtc { get; private set; }
    public int FailedLoginAttempts { get; private set; }
    public DateTime? LockoutEndUtc { get; private set; }
    public DateTime? LastLoginAtUtc { get; private set; }
    public bool ExcludeFromInboxes { get; private set; }
    public string ForensicTraceCode { get; private set; } = string.Empty;

    public Employee Employee { get; private set; } = null!;
    public RoleTemplate RoleTemplate { get; private set; } = null!;
    public IReadOnlyCollection<PasswordHistory> PasswordHistories => _passwordHistories;
    public IReadOnlyCollection<UserPermissionOverride> PermissionOverrides => _permissionOverrides;
    public IReadOnlyCollection<UserSession> Sessions => _sessions;
    public IReadOnlyCollection<UserYearAccess> YearAccesses => _yearAccesses;

    public bool IsLockedOut(DateTime utcNow) => LockoutEndUtc.HasValue && LockoutEndUtc.Value > utcNow;

    public void RecordFailedLogin(DateTime utcNow, int maxAttempts = 5, int lockoutMinutes = 15)
    {
        FailedLoginAttempts++;
        if (FailedLoginAttempts >= maxAttempts)
        {
            LockoutEndUtc = utcNow.AddMinutes(lockoutMinutes);
        }
    }

    public void RecordSuccessfulLogin(DateTime utcNow)
    {
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        LastLoginAtUtc = utcNow;
    }

    public void Unlock(DateTime utcNow, Guid actorUserId)
    {
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ChangePassword(string newHash, byte[] newSalt, bool mustChangeOnNextLogin, DateTime utcNow, Guid? actorUserId)
    {
        PasswordHash = newHash;
        PasswordSalt = newSalt;
        MustChangePassword = mustChangeOnNextLogin;
        PasswordChangedAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void UpdateAccessPolicy(
        Guid roleTemplateId,
        RlsScopeLevel rlsScopeLevel,
        SecrecyLevel maxClearanceLevel,
        bool isAdminAppAllowed,
        bool isActive,
        bool excludeFromInboxes,
        DateTime utcNow,
        Guid? actorUserId)
    {
        RoleTemplateId = roleTemplateId;
        RlsScopeLevel = rlsScopeLevel;
        MaxClearanceLevel = maxClearanceLevel;
        IsAdminAppAllowed = isAdminAppAllowed;
        IsActive = isActive;
        ExcludeFromInboxes = excludeFromInboxes;
        MarkUpdated(utcNow, actorUserId);
    }

    public void EnsureForensicTraceCode(string code)
    {
        if (!string.IsNullOrWhiteSpace(ForensicTraceCode)) return;
        ForensicTraceCode = code.Trim().ToUpperInvariant();
    }
}

public class PasswordHistory : AppendOnlyEntity
{
    protected PasswordHistory() { }

    public PasswordHistory(Guid userId, string passwordHash, byte[] passwordSalt, DateTime createdAtUtc)
    {
        UserId = userId;
        PasswordHash = passwordHash;
        PasswordSalt = passwordSalt;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid UserId { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    public byte[] PasswordSalt { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }

    public User User { get; private set; } = null!;
}

public class UserPermissionOverride : AuditableEntity
{
    protected UserPermissionOverride() { }

    public UserPermissionOverride(
        Guid userId,
        Guid permissionId,
        bool isGranted,
        string reasonAr,
        Guid grantedByUserId,
        DateTime utcNow,
        DateTime? expiresAtUtc = null)
    {
        UserId = userId;
        PermissionId = permissionId;
        IsGranted = isGranted;
        ReasonAr = reasonAr.Trim();
        GrantedByUserId = grantedByUserId;
        ExpiresAtUtc = expiresAtUtc;
        MarkCreated(utcNow, grantedByUserId);
    }

    public Guid UserId { get; private set; }
    public Guid PermissionId { get; private set; }
    public bool IsGranted { get; private set; }
    public string ReasonAr { get; private set; } = string.Empty;
    public Guid GrantedByUserId { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }

    public User User { get; private set; } = null!;
    public Permission Permission { get; private set; } = null!;
}

public class UserSession : AppendOnlyEntity
{
    protected UserSession() { }

    public UserSession(
        Guid id,
        Guid userId,
        string sessionTokenJti,
        string refreshTokenHash,
        DateTime refreshTokenExpiresAtUtc,
        string clientApp,
        string deviceName,
        string ipAddress,
        string? userAgent,
        DateTime utcNow)
    {
        Id = id;
        UserId = userId;
        SessionTokenJti = sessionTokenJti;
        RefreshTokenHash = refreshTokenHash;
        RefreshTokenExpiresAtUtc = refreshTokenExpiresAtUtc;
        ClientApp = clientApp;
        DeviceName = deviceName;
        IpAddress = ipAddress;
        UserAgent = userAgent;
        CreatedAtUtc = utcNow;
        LastActivityAtUtc = utcNow;
    }

    public Guid UserId { get; private set; }
    public string SessionTokenJti { get; private set; } = string.Empty;
    public string RefreshTokenHash { get; private set; } = string.Empty;
    public string? PreviousRefreshTokenHash { get; private set; }
    public DateTime RefreshTokenExpiresAtUtc { get; private set; }
    public string ClientApp { get; private set; } = string.Empty;
    public string DeviceName { get; private set; } = string.Empty;
    public string IpAddress { get; private set; } = string.Empty;
    public string? UserAgent { get; private set; }
    public bool IsRevoked { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevokedReason { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime LastActivityAtUtc { get; private set; }

    public User User { get; private set; } = null!;

    public void RotateRefreshToken(string newHash, DateTime newExpiresAtUtc, DateTime utcNow)
    {
        PreviousRefreshTokenHash = RefreshTokenHash;
        RefreshTokenHash = newHash;
        RefreshTokenExpiresAtUtc = newExpiresAtUtc;
        LastActivityAtUtc = utcNow;
    }

    public void Touch(DateTime utcNow) => LastActivityAtUtc = utcNow;

    public void Revoke(string reason, DateTime utcNow)
    {
        IsRevoked = true;
        RevokedAtUtc = utcNow;
        RevokedReason = reason;
    }
}

public class UserYearAccess
{
    protected UserYearAccess() { }

    public UserYearAccess(Guid userId, short hijriYear, bool canRead, bool canRegister, DateTime grantedAtUtc)
    {
        UserId = userId;
        HijriYear = hijriYear;
        CanRead = canRead;
        CanRegister = canRegister;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid UserId { get; private set; }
    public short HijriYear { get; private set; }
    public bool CanRead { get; private set; }
    public bool CanRegister { get; private set; }
    public DateTime GrantedAtUtc { get; private set; }

    public User User { get; private set; } = null!;
}

public class GovernanceChangeRequest : AuditableEntity
{
    protected GovernanceChangeRequest() { }

    public GovernanceChangeRequest(
        string requestNumber,
        ChangeRequestType requestType,
        string targetEntityName,
        string? targetEntityId,
        Guid requestedByUserId,
        string payloadJson,
        string? previousSnapshotJson,
        string justificationAr,
        DateTime utcNow)
    {
        RequestNumber = requestNumber;
        RequestType = requestType;
        TargetEntityName = targetEntityName;
        TargetEntityId = targetEntityId;
        RequestedByUserId = requestedByUserId;
        RequestedAtUtc = utcNow;
        PayloadJson = payloadJson;
        PreviousSnapshotJson = previousSnapshotJson;
        JustificationAr = justificationAr.Trim();
        Status = ChangeRequestStatus.Pending;
        MarkCreated(utcNow, requestedByUserId);
    }

    public string RequestNumber { get; private set; } = string.Empty;
    public ChangeRequestType RequestType { get; private set; }
    public string TargetEntityName { get; private set; } = string.Empty;
    public string? TargetEntityId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public string PayloadJson { get; private set; } = string.Empty;
    public string? PreviousSnapshotJson { get; private set; }
    public string JustificationAr { get; private set; } = string.Empty;
    public ChangeRequestStatus Status { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? ReviewNotesAr { get; private set; }

    public void Approve(Guid reviewerUserId, string? notesAr, DateTime utcNow)
    {
        if (reviewerUserId == RequestedByUserId)
        {
            throw new Exceptions.DomainRuleException("BR-MAKER-CHECKER", "يُمنع اعتماد طلب التغيير ذاتياً بواسطة نفس المسؤول الذي أنشأه.");
        }

        if (Status != ChangeRequestStatus.Pending)
        {
            throw new Exceptions.DomainRuleException("BR-CHANGE-REQ-STATE", "لا يمكن اعتماد طلب غير معلق.");
        }

        Status = ChangeRequestStatus.Approved;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = utcNow;
        ReviewNotesAr = notesAr?.Trim();
        MarkUpdated(utcNow, reviewerUserId);
    }

    public void Reject(Guid reviewerUserId, string notesAr, DateTime utcNow)
    {
        if (reviewerUserId == RequestedByUserId)
        {
            throw new Exceptions.DomainRuleException("BR-MAKER-CHECKER", "يُمنع البت في طلب التغيير ذاتياً بواسطة نفس المسؤول الذي أنشأه.");
        }

        if (Status != ChangeRequestStatus.Pending)
        {
            throw new Exceptions.DomainRuleException("BR-CHANGE-REQ-STATE", "لا يمكن رفض طلب غير معلق.");
        }

        Status = ChangeRequestStatus.Rejected;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = utcNow;
        ReviewNotesAr = notesAr.Trim();
        MarkUpdated(utcNow, reviewerUserId);
    }
}
