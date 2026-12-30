using Tarasol.Domain.Entities.Core;

namespace Tarasol.Application.Common.Interfaces;

public interface IEffectivePermissionResolver
{
    Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> HasPermissionAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default);
}

public interface ICorrespondenceVisibilityFilter
{
    Task<IQueryable<Correspondence>> ApplyVisibilityFilterAsync(
        IQueryable<Correspondence> query,
        CancellationToken cancellationToken = default);

    Task<bool> CanAccessCorrespondenceAsync(Guid correspondenceId, CancellationToken cancellationToken = default);
}

public interface IAuthService
{
    Task<AuthLoginResponse> LoginAsync(AuthLoginRequest request, string ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<AuthLoginResponse> RefreshAsync(string refreshToken, string ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task LogoutAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);
    Task ChangePasswordAsync(Guid userId, Guid currentSessionId, string currentPassword, string newPassword, CancellationToken cancellationToken = default);
    Task<CurrentUserProfileDto> GetCurrentProfileAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed record AuthLoginRequest(
    string Username,
    string Password,
    string ClientApp,
    string? DeviceName = null);

public sealed record AuthRefreshRequest(string RefreshToken);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);

public sealed record AuthLoginResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    CurrentUserProfileDto User);

public sealed record CurrentUserProfileDto(
    Guid UserId,
    Guid EmployeeId,
    string Username,
    string FullNameAr,
    string JobTitleAr,
    Guid DepartmentId,
    string DepartmentNameAr,
    Guid? SectionId,
    string? SectionNameAr,
    string RoleCode,
    string RoleNameAr,
    bool IsAdminApp,
    byte RlsScopeLevel,
    byte ClearanceLevel,
    bool MustChangePassword,
    IReadOnlyList<short> AllowedHijriYears,
    IReadOnlyList<string> EffectivePermissions,
    DateTimeOffset ServerUtcNow,
    string ServerHijriDate,
    string ForensicTraceCode = "");
