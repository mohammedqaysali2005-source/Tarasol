using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Infrastructure.Security;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "Tarasol.Api";
    public string Audience { get; set; } = "Tarasol.Clients";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenHours { get; set; } = 8;
    public int AbsoluteSessionHours { get; set; } = 12;
}

public static class TarasolClaimTypes
{
    public const string EmployeeId = "employee_id";
    public const string DepartmentId = "department_id";
    public const string SectionId = "section_id";
    public const string IsAdminApp = "is_admin_app";
    public const string RlsScopeLevel = "rls_scope";
    public const string ClearanceLevel = "clearance";
    public const string MustChangePassword = "must_change_password";
    public const string ForensicCode = "forensic_code";
}

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtSettings _settings;
    private readonly IServerClock _clock;

    public JwtTokenService(IOptions<JwtSettings> settings, IServerClock clock)
    {
        _settings = settings.Value;
        _clock = clock;
    }

    public string GenerateAccessToken(JwtUserClaims claims)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_settings.SigningKey);
        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 UTF-8 bytes.");
        }

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);

        var now = _clock.UtcNow.UtcDateTime;
        var jwtClaims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, claims.UserId.ToString()),
            new(JwtRegisteredClaimNames.Jti, claims.SessionId.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, claims.Username),
            new(ClaimTypes.NameIdentifier, claims.UserId.ToString()),
            new(ClaimTypes.Name, claims.Username),
            new(ClaimTypes.Role, claims.RoleCode),
            new(TarasolClaimTypes.EmployeeId, claims.EmployeeId.ToString()),
            new(TarasolClaimTypes.DepartmentId, claims.DepartmentId.ToString()),
            new(TarasolClaimTypes.SectionId, claims.SectionId.ToString()),
            new(TarasolClaimTypes.IsAdminApp, claims.IsAdminApp ? "true" : "false"),
            new(TarasolClaimTypes.RlsScopeLevel, claims.RlsScopeLevel.ToString()),
            new(TarasolClaimTypes.ClearanceLevel, claims.ClearanceLevel.ToString()),
            new(TarasolClaimTypes.MustChangePassword, claims.MustChangePassword ? "true" : "false"),
            new(TarasolClaimTypes.ForensicCode, claims.ForensicTraceCode ?? string.Empty)
        };

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: jwtClaims,
            notBefore: now,
            expires: now.AddMinutes(_settings.AccessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (string RawRefreshToken, string RefreshTokenHash) GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        var raw = Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        return (raw, HashRefreshToken(raw));
    }

    public string HashRefreshToken(string rawRefreshToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken));
        return Convert.ToHexString(bytes);
    }
}
