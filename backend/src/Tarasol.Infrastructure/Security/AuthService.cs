using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Domain.ValueObjects;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Security;

public sealed class AuthService : IAuthService
{
    private const string UnifiedLoginErrorAr = "اسم المستخدم أو كلمة المرور غير صحيحة.";
    private static readonly string[] AllowedClientApps = ["DesktopWpf", "AdminWeb"];

    private readonly TarasolDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwt;
    private readonly IEffectivePermissionResolver _permissions;
    private readonly IServerClock _clock;
    private readonly JwtSettings _jwtSettings;
    private readonly string _dummyPasswordHash;
    private readonly byte[] _dummyPasswordSalt;

    public AuthService(
        TarasolDbContext db,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwt,
        IEffectivePermissionResolver permissions,
        IServerClock clock,
        IOptions<JwtSettings> jwtSettings)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwt = jwt;
        _permissions = permissions;
        _clock = clock;
        _jwtSettings = jwtSettings.Value;
        (_dummyPasswordHash, _dummyPasswordSalt) = _passwordHasher.HashPassword("DummyTimingMitigation!#2026");
    }

    public async Task<AuthLoginResponse> LoginAsync(
        AuthLoginRequest request,
        string ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var utcNowOffset = _clock.UtcNow;
        var utcNow = utcNowOffset.UtcDateTime;
        var clientApp = string.IsNullOrWhiteSpace(request.ClientApp) ? "DesktopWpf" : request.ClientApp.Trim();
        var rawUsername = (request.Username ?? string.Empty).Trim().ToLowerInvariant();
        var deviceName = string.IsNullOrWhiteSpace(request.DeviceName) ? "UnknownDevice" : request.DeviceName.Trim();

        if (!AllowedClientApps.Any(a => string.Equals(a, clientApp, StringComparison.OrdinalIgnoreCase)))
        {
            _db.LoginLogs.Add(new LoginLog(utcNow, Truncate(rawUsername, 100), null, Truncate(clientApp, 50), Truncate(ipAddress, 64), Truncate(deviceName, 128), false, "InvalidClientApp"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new ForbiddenAccessException("BR-CLIENT-APP", "تطبيق العميل غير مصرح به.");
        }

        clientApp = AllowedClientApps.First(a => string.Equals(a, clientApp, StringComparison.OrdinalIgnoreCase));
        var safeIp = Truncate(ipAddress, 64);
        var safeDevice = Truncate(deviceName, 128);
        var safeUsernameLog = Truncate(rawUsername, 100);

        if (string.IsNullOrWhiteSpace(rawUsername) || string.IsNullOrWhiteSpace(request.Password) ||
            rawUsername.All(char.IsDigit))
        {
            _passwordHasher.VerifyPassword(request.Password ?? string.Empty, _dummyPasswordHash, _dummyPasswordSalt);
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, null, clientApp, safeIp, safeDevice, false, "InvalidInputOrNumericRejected"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAccessException(UnifiedLoginErrorAr);
        }

        var user = await _db.Users
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .Include(u => u.Employee).ThenInclude(e => e.Section)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Username == rawUsername, cancellationToken);

        if (user is null)
        {
            _passwordHasher.VerifyPassword(request.Password, _dummyPasswordHash, _dummyPasswordSalt);
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, null, clientApp, safeIp, safeDevice, false, "UnknownUsername"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAccessException(UnifiedLoginErrorAr);
        }

        if (user.IsLockedOut(utcNow))
        {
            var remainingSeconds = Math.Max(1, (int)Math.Ceiling((user.LockoutEndUtc!.Value - utcNow).TotalSeconds));
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, user.Id, clientApp, safeIp, safeDevice, false, "AccountLockedOut"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new AccountLockedException(remainingSeconds, "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الخاطئة. يرجى المحاولة لاحقاً.");
        }

        if (!user.IsActive || !user.Employee.IsActive)
        {
            _passwordHasher.VerifyPassword(request.Password, _dummyPasswordHash, _dummyPasswordSalt);
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, user.Id, clientApp, safeIp, safeDevice, false, "AccountInactive"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAccessException(UnifiedLoginErrorAr);
        }

        var maxAttempts = await ReadIntSettingAsync("Security.LockoutMaxAttempts", 5, 3, 20, cancellationToken);
        var lockoutMinutes = await ReadIntSettingAsync("Security.LockoutMinutes", 15, 1, 1440, cancellationToken);

        if (!_passwordHasher.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt))
        {
            user.RecordFailedLogin(utcNow, maxAttempts, lockoutMinutes);
            var lockedNow = user.IsLockedOut(utcNow);
            _db.LoginLogs.Add(new LoginLog(
                utcNow,
                safeUsernameLog,
                user.Id,
                clientApp,
                safeIp,
                safeDevice,
                false,
                lockedNow ? $"LockoutTriggeredAfter{maxAttempts}Failures" : "BadPassword"));
            await _db.SaveChangesAsync(cancellationToken);

            if (lockedNow)
            {
                var remainingSeconds = Math.Max(1, (int)Math.Ceiling((user.LockoutEndUtc!.Value - utcNow).TotalSeconds));
                throw new AccountLockedException(remainingSeconds, $"تم تجاوز الحد الأقصى لمحاولات الدخول ({maxAttempts} محاولات). تم قفل الحساب لمدة {lockoutMinutes} دقيقة.");
            }

            throw new UnauthorizedAccessException(UnifiedLoginErrorAr);
        }

        var isItAdminAccount = user.IsAdminAppAllowed || string.Equals(user.RoleTemplate.Code, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);

        if (string.Equals(clientApp, "AdminWeb", StringComparison.OrdinalIgnoreCase) &&
            (!user.IsAdminAppAllowed || !string.Equals(user.RoleTemplate.Code, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, user.Id, clientApp, safeIp, safeDevice, false, "AdminPortalForbidden"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new ForbiddenAccessException("BR-ADMIN-PORTAL", "هذا الحساب غير مخول للدخول إلى بوابة إدارة تقنية المعلومات.");
        }

        if (string.Equals(clientApp, "DesktopWpf", StringComparison.OrdinalIgnoreCase) && isItAdminAccount)
        {
            _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, user.Id, clientApp, safeIp, safeDevice, false, "ItAdminDesktopForbidden"));
            await _db.SaveChangesAsync(cancellationToken);
            throw new ForbiddenAccessException("BR-ADMIN-DESKTOP-FORBIDDEN", "حسابات إدارة تقنية المعلومات مخصصة لبوابة الإدارة الشبكية فقط ولا يُسمح بدخولها من تطبيق الموظفين.");
        }

        user.RecordSuccessfulLogin(utcNow);

        var sessionId = Guid.NewGuid();
        var (rawRefresh, refreshHash) = _jwt.GenerateRefreshToken();
        var refreshExpUtc = utcNow.AddHours(_jwtSettings.RefreshTokenHours);
        var absExpUtc = utcNow.AddHours(Math.Max(1, _jwtSettings.AbsoluteSessionHours));
        if (refreshExpUtc > absExpUtc) refreshExpUtc = absExpUtc;

        var session = new UserSession(
            sessionId,
            user.Id,
            sessionId.ToString("N"),
            refreshHash,
            refreshExpUtc,
            clientApp,
            safeDevice,
            safeIp,
            TruncateOrNull(userAgent, 500),
            utcNow);

        _db.UserSessions.Add(session);
        _db.LoginLogs.Add(new LoginLog(utcNow, safeUsernameLog, user.Id, clientApp, safeIp, safeDevice, true, null, sessionId));
        await _db.SaveChangesAsync(cancellationToken);

        return await BuildAuthResponseAsync(user, sessionId, rawRefresh, refreshExpUtc, utcNowOffset, cancellationToken);
    }

    public async Task<AuthLoginResponse> RefreshAsync(
        string refreshToken,
        string ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new UnauthorizedAccessException("رمز التحديث مطلوب.");
        }

        var utcNowOffset = _clock.UtcNow;
        var utcNow = utcNowOffset.UtcDateTime;
        var tokenHash = _jwt.HashRefreshToken(refreshToken.Trim());

        var session = await _db.UserSessions
            .Include(s => s.User).ThenInclude(u => u.Employee).ThenInclude(e => e.Department)
            .Include(s => s.User).ThenInclude(u => u.Employee).ThenInclude(e => e.Section)
            .Include(s => s.User).ThenInclude(u => u.RoleTemplate)
            .FirstOrDefaultAsync(s => s.RefreshTokenHash == tokenHash, cancellationToken);

        if (session is null)
        {
            // Refresh-token reuse detection: if an already-rotated token is presented, revoke the entire session immediately.
            var reusedSession = await _db.UserSessions
                .FirstOrDefaultAsync(s => s.PreviousRefreshTokenHash == tokenHash, cancellationToken);
            if (reusedSession is not null && !reusedSession.IsRevoked)
            {
                reusedSession.Revoke("تم رصد إعادة استخدام رمز تحديث قديم (Reuse Detection) — إبطال أمني للجلسة", utcNow);
                _db.AuditLogs.Add(new AuditLog(
                    utcNow, reusedSession.UserId, null, reusedSession.Id, Truncate(ipAddress, 64),
                    "RefreshTokenReuseDetected", nameof(UserSession), reusedSession.Id.ToString(),
                    null, null, null, "إبطال الجلسة فوراً بسبب رصد إعادة استخدام رمز تحديث سابق"));
                await _db.SaveChangesAsync(cancellationToken);
            }

            throw new UnauthorizedAccessException("انتهت صلاحية الجلسة أو تم إلغاؤها.");
        }

        var absoluteCapUtc = session.CreatedAtUtc.AddHours(Math.Max(1, _jwtSettings.AbsoluteSessionHours));
        if (session.IsRevoked || session.RefreshTokenExpiresAtUtc <= utcNow || absoluteCapUtc <= utcNow ||
            !session.User.IsActive || session.User.IsDeleted || !session.User.Employee.IsActive)
        {
            if (!session.IsRevoked && absoluteCapUtc <= utcNow)
            {
                session.Revoke("انتهاء العمر الأقصى للجلسة", utcNow);
                await _db.SaveChangesAsync(cancellationToken);
            }

            throw new UnauthorizedAccessException("انتهت صلاحية الجلسة أو تم إلغاؤها.");
        }

        var (newRawRefresh, newRefreshHash) = _jwt.GenerateRefreshToken();
        var newExpUtc = utcNow.AddHours(_jwtSettings.RefreshTokenHours);
        if (newExpUtc > absoluteCapUtc) newExpUtc = absoluteCapUtc;

        session.RotateRefreshToken(newRefreshHash, newExpUtc, utcNow);
        await _db.SaveChangesAsync(cancellationToken);

        return await BuildAuthResponseAsync(session.User, session.Id, newRawRefresh, newExpUtc, utcNowOffset, cancellationToken);
    }

    public async Task LogoutAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        var session = await _db.UserSessions
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, cancellationToken);

        if (session is not null && !session.IsRevoked)
        {
            session.Revoke("تسجيل خروج من قبل المستخدم", utcNow);
            _db.AuditLogs.Add(new AuditLog(
                utcNow, userId, session.User?.Username, sessionId, session.IpAddress,
                "Logout", nameof(UserSession), sessionId.ToString(), null, null, null, "تسجيل خروج وإبطال الجلسة"));
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        Guid currentSessionId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        var user = await _db.Users
            .Include(u => u.PasswordHistories)
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (!_passwordHasher.VerifyPassword(currentPassword, user.PasswordHash, user.PasswordSalt))
        {
            throw new DomainRuleException("BR-PWD-CURRENT", "كلمة المرور الحالية غير صحيحة.");
        }

        var minLen = await ReadIntSettingAsync("Security.PasswordMinLength", PasswordComplexityPolicy.DefaultMinLength, 6, 64, cancellationToken);
        var historyCount = await ReadIntSettingAsync("Security.PasswordHistoryCount", PasswordComplexityPolicy.HistoryRetentionCount, 1, 20, cancellationToken);

        PasswordComplexityPolicy.EnsureValid(newPassword, minLen);

        var recentHistories = user.PasswordHistories
            .OrderByDescending(h => h.CreatedAtUtc)
            .Take(historyCount)
            .ToList();

        if (_passwordHasher.VerifyPassword(newPassword, user.PasswordHash, user.PasswordSalt) ||
            recentHistories.Any(h => _passwordHasher.VerifyPassword(newPassword, h.PasswordHash, h.PasswordSalt)))
        {
            throw new DomainRuleException("BR-PWD-REUSE", $"لا يمكن إعادة استخدام أي من آخر {historyCount} كلمات مرور سابقة.");
        }

        var (newHash, newSalt) = _passwordHasher.HashPassword(newPassword);
        user.ChangePassword(newHash, newSalt, mustChangeOnNextLogin: false, utcNow, user.Id);
        _db.PasswordHistories.Add(new PasswordHistory(user.Id, newHash, newSalt, utcNow));

        // Revoke other active sessions for this user upon password change
        var otherSessions = await _db.UserSessions
            .Where(s => s.UserId == userId && s.Id != currentSessionId && !s.IsRevoked)
            .ToListAsync(cancellationToken);
        foreach (var s in otherSessions)
        {
            s.Revoke("تغيير كلمة المرور", utcNow);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<int> ReadIntSettingAsync(string key, int fallback, int min, int max, CancellationToken ct)
    {
        var raw = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return int.TryParse(raw, out var val) ? Math.Clamp(val, min, max) : fallback;
    }

    private static string Truncate(string? value, int maxLen)
    {
        var v = value ?? string.Empty;
        return v.Length <= maxLen ? v : v[..maxLen];
    }

    private static string? TruncateOrNull(string? value, int maxLen)
        => string.IsNullOrEmpty(value) ? null : Truncate(value, maxLen);

    public async Task<CurrentUserProfileDto> GetCurrentProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .Include(u => u.Employee).ThenInclude(e => e.Section)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        return await BuildUserProfileAsync(user, _clock.UtcNow, cancellationToken);
    }

    private async Task<AuthLoginResponse> BuildAuthResponseAsync(
        User user,
        Guid sessionId,
        string rawRefresh,
        DateTime refreshExpUtc,
        DateTimeOffset utcNowOffset,
        CancellationToken ct)
    {
        var claims = new JwtUserClaims(
            user.Id,
            sessionId,
            user.EmployeeId,
            user.Employee.DepartmentId,
            user.Employee.SectionId ?? Guid.Empty,
            user.Username,
            user.RoleTemplate.Code,
            user.IsAdminAppAllowed,
            (byte)user.RlsScopeLevel,
            (byte)user.MaxClearanceLevel,
            user.MustChangePassword,
            user.ForensicTraceCode);

        var accessToken = _jwt.GenerateAccessToken(claims);
        var profile = await BuildUserProfileAsync(user, utcNowOffset, ct);

        return new AuthLoginResponse(
            accessToken,
            rawRefresh,
            utcNowOffset.AddMinutes(_jwtSettings.AccessTokenMinutes),
            new DateTimeOffset(refreshExpUtc, TimeSpan.Zero),
            profile);
    }

    private async Task<CurrentUserProfileDto> BuildUserProfileAsync(User user, DateTimeOffset utcNowOffset, CancellationToken ct)
    {
        var allowedYears = await _db.UserYearAccess
            .AsNoTracking()
            .Where(y => y.UserId == user.Id && y.CanRead)
            .OrderByDescending(y => y.HijriYear)
            .Select(y => y.HijriYear)
            .ToListAsync(ct);

        var perms = await _permissions.GetEffectivePermissionsAsync(user.Id, ct);

        var baseHijri = OfficialHijriDate.FromServerUtc(utcNowOffset, 0);
        var adjRule = await _db.HijriAdjustmentRules
            .AsNoTracking()
            .Where(r => r.HijriYear == (short)baseHijri.Year && r.HijriMonth == (byte)baseHijri.Month)
            .Select(r => (int?)r.OffsetDays)
            .FirstOrDefaultAsync(ct) ?? 0;

        var effectiveHijri = OfficialHijriDate.FromServerUtc(utcNowOffset, Math.Clamp(adjRule, -2, 2));

        return new CurrentUserProfileDto(
            user.Id,
            user.EmployeeId,
            user.Username,
            user.Employee.FullNameAr,
            user.Employee.JobTitleAr,
            user.Employee.DepartmentId,
            user.Employee.Department.NameAr,
            user.Employee.SectionId,
            user.Employee.Section?.NameAr,
            user.RoleTemplate.Code,
            user.RoleTemplate.NameAr,
            user.IsAdminAppAllowed,
            (byte)user.RlsScopeLevel,
            (byte)user.MaxClearanceLevel,
            user.MustChangePassword,
            allowedYears,
            perms.OrderBy(p => p).ToList(),
            utcNowOffset,
            effectiveHijri.ToIsoString(),
            user.ForensicTraceCode);
    }
}
