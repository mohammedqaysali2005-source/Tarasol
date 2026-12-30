using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Security;

public static class MakerCheckerGuard
{
    public static async Task EnsureDirectChangeOrSingleAdminAsync(
        TarasolDbContext db,
        ICurrentUserService currentUser,
        IServerClock clock,
        string actionDescription,
        CancellationToken cancellationToken = default)
    {
        var activeItAdmins = await db.Users.AsNoTracking()
            .CountAsync(u => u.IsActive && u.IsAdminAppAllowed && u.RoleTemplate.Code == RoleCodes.ItSystemAdmin, cancellationToken);

        if (activeItAdmins >= 2)
        {
            throw new DomainRuleException(
                "BR-MAKER-CHECKER-REQUIRED",
                $"يتطلب تنفيذ ({actionDescription}) إنشاء طلب تغيير واعتماده من مسؤول نظام آخر (Maker-Checker) نظراً لوجود {activeItAdmins} مسؤولي نظام نشطين.");
        }

        db.AuditLogs.Add(new AuditLog(
            clock.UtcNow.UtcDateTime,
            currentUser.UserId,
            currentUser.Username ?? "system",
            currentUser.SessionId,
            currentUser.IpAddress,
            "SingleAdminBypass",
            "Governance",
            null,
            null,
            null,
            summaryAr: $"تعديل مباشر بمسؤول نظام واحد نشط فقط: {actionDescription}"));
    }
}
