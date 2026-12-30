using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ICurrentUserService _currentUser;

    public AuthController(IAuthService authService, ICurrentUserService currentUser)
    {
        _authService = authService;
        _currentUser = currentUser;
    }

    private const string RefreshCookieName = "tarasol_admin_rt";

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    [ProducesResponseType(typeof(AuthLoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    public async Task<ActionResult<AuthLoginResponse>> Login(
        [FromBody] AuthLoginRequest request,
        CancellationToken cancellationToken)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var ua = Request.Headers.UserAgent.ToString();
        var result = await _authService.LoginAsync(request, ip, ua, cancellationToken);
        if (string.Equals(request.ClientApp, "AdminWeb", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(result.RefreshToken))
        {
            SetAdminRefreshCookie(result.RefreshToken, result.RefreshTokenExpiresAtUtc);
        }
        return Ok(result);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-refresh")]
    [ProducesResponseType(typeof(AuthLoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthLoginResponse>> Refresh(
        [FromBody] AuthRefreshRequest? request,
        CancellationToken cancellationToken)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var ua = Request.Headers.UserAgent.ToString();
        var rawToken = !string.IsNullOrWhiteSpace(request?.RefreshToken)
            ? request!.RefreshToken
            : Request.Cookies[RefreshCookieName] ?? string.Empty;
        var result = await _authService.RefreshAsync(rawToken, ip, ua, cancellationToken);
        if (Request.Cookies.ContainsKey(RefreshCookieName) || result.User.IsAdminApp)
        {
            SetAdminRefreshCookie(result.RefreshToken, result.RefreshTokenExpiresAtUtc);
        }
        return Ok(result);
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId.HasValue && _currentUser.SessionId.HasValue)
        {
            await _authService.LogoutAsync(_currentUser.UserId.Value, _currentUser.SessionId.Value, cancellationToken);
        }

        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Request.IsHttps,
            Path = "/api/auth"
        });
        return NoContent();
    }

    private void SetAdminRefreshCookie(string refreshToken, DateTimeOffset expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Request.IsHttps,
            Expires = expiresAtUtc,
            Path = "/api/auth"
        });
    }

    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue || !_currentUser.SessionId.HasValue)
        {
            return Unauthorized();
        }

        await _authService.ChangePasswordAsync(
            _currentUser.UserId.Value,
            _currentUser.SessionId.Value,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(CurrentUserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentUserProfileDto>> GetMe(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
        {
            return Unauthorized();
        }

        var profile = await _authService.GetCurrentProfileAsync(_currentUser.UserId.Value, cancellationToken);
        return Ok(profile);
    }
}
