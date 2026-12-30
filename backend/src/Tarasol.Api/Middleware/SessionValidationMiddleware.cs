using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Middleware;

public sealed class SessionValidationMiddleware
{
    private static readonly string[] MustChangePasswordAllowedPaths =
    [
        "/api/auth/change-password",
        "/api/auth/logout",
        "/api/auth/me",
        "/health"
    ];

    private readonly RequestDelegate _next;

    public SessionValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUserService currentUser,
        TarasolDbContext db,
        IServerClock clock)
    {
        if (currentUser.IsAuthenticated)
        {
            if (currentUser.UserId is null || currentUser.SessionId is null)
            {
                await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "جلسة غير صالحة.", "AUTH-INVALID-SESSION");
                return;
            }

            var utcNow = clock.UtcNow.UtcDateTime;
            var sessionInfo = await db.UserSessions
                .AsNoTracking()
                .Where(s => s.Id == currentUser.SessionId.Value && s.UserId == currentUser.UserId.Value)
                .Select(s => new
                {
                    s.IsRevoked,
                    s.RefreshTokenExpiresAtUtc,
                    UserActive = s.User.IsActive && !s.User.IsDeleted,
                    s.User.MustChangePassword
                })
                .FirstOrDefaultAsync(context.RequestAborted);

            if (sessionInfo is null ||
                sessionInfo.IsRevoked ||
                sessionInfo.RefreshTokenExpiresAtUtc <= utcNow ||
                !sessionInfo.UserActive)
            {
                await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "تم إنهاء الجلسة أو إلغاء صلاحية المستخدم.", "AUTH-SESSION-REVOKED");
                return;
            }

            var path = context.Request.Path.Value ?? string.Empty;
            if (sessionInfo.MustChangePassword &&
                !MustChangePasswordAllowedPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "يجب تغيير كلمة المرور أولاً قبل متابعة استخدام النظام.",
                    "BR-MUST-CHANGE-PASSWORD");
                return;
            }
        }

        await _next(context);
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string detail, string ruleCode)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json; charset=utf-8";
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = statusCode == StatusCodes.Status401Unauthorized ? "غير مصرح" : "محظور",
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["ruleCode"] = ruleCode;
        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
