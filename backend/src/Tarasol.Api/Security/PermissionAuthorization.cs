using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Infrastructure.Security;

namespace Tarasol.Api.Security;

public static class AuthPolicyNames
{
    public const string ItAdminOnly = "ItAdminOnly";
    public const string PermissionPrefix = "Permission:";
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class AuthorizePermissionAttribute : AuthorizeAttribute
{
    public AuthorizePermissionAttribute(string permissionCode)
    {
        Policy = $"{AuthPolicyNames.PermissionPrefix}{permissionCode}";
    }
}

public sealed record PermissionRequirement(string PermissionCode) : IAuthorizationRequirement;

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PermissionAuthorizationHandler(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();
        if (currentUser.UserId is null)
        {
            return;
        }

        var resolver = scope.ServiceProvider.GetRequiredService<IEffectivePermissionResolver>();
        if (await resolver.HasPermissionAsync(currentUser.UserId.Value, requirement.PermissionCode))
        {
            context.Succeed(requirement);
        }
    }
}

public sealed class TarasolAuthorizationPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback;

    public TarasolAuthorizationPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        _fallback = new DefaultAuthorizationPolicyProvider(options);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();
    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (string.Equals(policyName, AuthPolicyNames.ItAdminOnly, StringComparison.Ordinal))
        {
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireRole(RoleCodes.ItSystemAdmin)
                .RequireClaim(TarasolClaimTypes.IsAdminApp, "true")
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        if (policyName.StartsWith(AuthPolicyNames.PermissionPrefix, StringComparison.Ordinal))
        {
            var permissionCode = policyName[AuthPolicyNames.PermissionPrefix.Length..];
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permissionCode))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return _fallback.GetPolicyAsync(policyName);
    }
}
