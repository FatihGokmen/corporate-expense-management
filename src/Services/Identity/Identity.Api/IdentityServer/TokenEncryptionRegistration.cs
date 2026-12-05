using BuildingBlocks.Web.Authentication;
using Duende.IdentityServer.Services;
using Duende.IdentityServer.Validation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity.Api.IdentityServer;

public static class TokenEncryptionRegistration
{
    /// <summary>Must run after AddIdentityServer: it replaces the token creation service and wraps the token validator.</summary>
    public static IIdentityServerBuilder AddAccessTokenEncryption(this IIdentityServerBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        services.AddSingleton(AccessTokenEncryption.FromConfiguration(configuration));
        services.Replace(ServiceDescriptor.Transient<ITokenCreationService, EncryptedTokenCreationService>());

        var validator = services.LastOrDefault(d => d.ServiceType == typeof(ITokenValidator))?.ImplementationType
            ?? throw new InvalidOperationException("IdentityServer's token validator is not registered.");
        services.Replace(ServiceDescriptor.Transient<ITokenValidator>(sp => ActivatorUtilities.CreateInstance<DecryptingTokenValidator>(
            sp,
            (ITokenValidator)ActivatorUtilities.CreateInstance(sp, validator))));

        return builder;
    }
}
