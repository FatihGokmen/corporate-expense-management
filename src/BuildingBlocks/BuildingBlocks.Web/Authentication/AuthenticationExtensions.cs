using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Web.Authentication;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddPlatformAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        string audience)
    {
        var options = configuration.GetSection(PlatformAuthOptions.SectionName).Get<PlatformAuthOptions>()
            ?? throw new InvalidOperationException($"Missing '{PlatformAuthOptions.SectionName}' configuration.");
        var encryption = AccessTokenEncryption.FromConfiguration(configuration);

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = options.Authority;
                jwt.Audience = audience;
                jwt.RequireHttpsMetadata = options.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = CreateValidationParameters(options, audience, encryption);
                jwt.Events = new JwtBearerEvents { OnTokenValidated = RejectUnencryptedTokens };
            });

        services.AddPlatformAuthorization();
        return services;
    }

    public static TokenValidationParameters CreateValidationParameters(
        PlatformAuthOptions options,
        string audience,
        AccessTokenEncryption encryption)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(encryption);

        return new TokenValidationParameters
        {
            ValidIssuer = options.ValidIssuer ?? options.Authority,
            ValidAudience = audience,
            NameClaimType = PlatformClaims.Name,
            RoleClaimType = PlatformClaims.Role,
            ValidTypes = ["at+jwt"],
            ClockSkew = TimeSpan.FromSeconds(30),
            TokenDecryptionKey = encryption.Key,
        };
    }

    /// <summary>A signed but unencrypted token is valid on its own, so it has to be refused explicitly.</summary>
    public static Task RejectUnencryptedTokens(TokenValidatedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.SecurityToken is not JsonWebToken { InnerToken: not null })
        {
            context.Fail("Access tokens must be encrypted.");
        }

        return Task.CompletedTask;
    }
}
