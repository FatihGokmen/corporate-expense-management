using BuildingBlocks.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Web.Authentication;

public static class Policies
{
    public const string CanCreateExpense = nameof(CanCreateExpense);
    public const string CanApprove = nameof(CanApprove);
    public const string AdminOnly = nameof(AdminOnly);
    public const string InternalService = nameof(InternalService);

    public static IServiceCollection AddPlatformAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            // Endpoints without an explicit policy require a signed-in user; service tokens cannot use them.
            .SetDefaultPolicy(UserPolicy().Build())
            .SetFallbackPolicy(UserPolicy().Build())
            .AddPolicy(CanCreateExpense, policy => UserPolicy(policy).RequireRole(Roles.Personnel))
            .AddPolicy(CanApprove, policy => UserPolicy(policy).RequireRole(Roles.Hr, Roles.Admin))
            .AddPolicy(AdminOnly, policy => UserPolicy(policy).RequireRole(Roles.Admin))
            .AddPolicy(InternalService, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.User.IsInternalService()));

        return services;
    }

    private static AuthorizationPolicyBuilder UserPolicy(AuthorizationPolicyBuilder? builder = null) =>
        (builder ?? new AuthorizationPolicyBuilder())
            .RequireAuthenticatedUser()
            .RequireClaim(PlatformClaims.Subject)
            .RequireClaim(PlatformClaims.TenantId);
}
