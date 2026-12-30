using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Security;

namespace Tarasol.Api.Services;

public sealed class HttpCurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? UserId => ParseGuid(ClaimTypes.NameIdentifier) ?? ParseGuid(JwtRegisteredClaimNames.Sub);
    public Guid? SessionId => ParseGuid(JwtRegisteredClaimNames.Jti);
    public Guid? EmployeeId => ParseGuid(TarasolClaimTypes.EmployeeId);
    public Guid? DepartmentId => ParseGuid(TarasolClaimTypes.DepartmentId);
    public Guid? SectionId => ParseGuid(TarasolClaimTypes.SectionId);
    public string? Username => Principal?.FindFirstValue(ClaimTypes.Name) ?? Principal?.FindFirstValue(JwtRegisteredClaimNames.UniqueName);
    public string? RoleCode => Principal?.FindFirstValue(ClaimTypes.Role);
    public bool IsAdminApp => string.Equals(Principal?.FindFirstValue(TarasolClaimTypes.IsAdminApp), "true", StringComparison.OrdinalIgnoreCase);
    public byte RlsScopeLevel => byte.TryParse(Principal?.FindFirstValue(TarasolClaimTypes.RlsScopeLevel), out var v) ? v : (byte)0;
    public byte ClearanceLevel => byte.TryParse(Principal?.FindFirstValue(TarasolClaimTypes.ClearanceLevel), out var v) ? v : (byte)0;
    public bool MustChangePassword => string.Equals(Principal?.FindFirstValue(TarasolClaimTypes.MustChangePassword), "true", StringComparison.OrdinalIgnoreCase);
    public string? IpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public string? ForensicTraceCode => Principal?.FindFirstValue(TarasolClaimTypes.ForensicCode);

    private Guid? ParseGuid(string claimType)
    {
        var val = Principal?.FindFirstValue(claimType);
        return Guid.TryParse(val, out var parsed) && parsed != Guid.Empty ? parsed : null;
    }
}
