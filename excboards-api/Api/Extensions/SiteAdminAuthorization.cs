using Application.Auth;
using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace excboards_api.Extensions;

public sealed class SiteAdminRequirement : IAuthorizationRequirement;

// Checks the DB-backed (cached) admin state, not the JWT role claim, so revoking the role
// takes effect within the cache TTL instead of at access-token expiry.
public sealed class SiteAdminHandler(IUserAccessService userAccess) : AuthorizationHandler<SiteAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        SiteAdminRequirement requirement)
    {
        if (context.User.TryGetUserId() is not { } userId)
            return;

        var access = await userAccess.GetAsync(userId);
        if (access is { IsAdmin: true, IsBanned: false })
            context.Succeed(requirement);
    }
}

public static class SiteAdminAuthorizationExtensions
{
    public static IServiceCollection AddExcboardsAuthorization(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, SiteAdminHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.SiteAdmin, p => p.RequireAuthenticatedUser().AddRequirements(new SiteAdminRequirement()));
        return services;
    }
}
