using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Web.Authentication;

public sealed class PlatformAuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Address the API uses to download the identity server's signing keys (internal network address).</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>Issuer written into tokens. Fixed so that tokens are valid whichever address the client used.</summary>
    public string? ValidIssuer { get; set; }

    public bool RequireHttpsMetadata { get; set; } = true;
}

public static class AuthenticationExtensions
{
    public static IServiceCollection AddPlatformAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        string audience)
    {
        var options = configuration.GetSection(PlatformAuthOptions.SectionName).Get<PlatformAuthOptions>()
            ?? throw new InvalidOperationException($"Missing '{PlatformAuthOptions.SectionName}' configuration.");

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = options.Authority;
                jwt.Audience = audience;
                jwt.RequireHttpsMetadata = options.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = options.ValidIssuer ?? options.Authority,
                    ValidAudience = audience,
                    NameClaimType = PlatformClaims.Name,
                    RoleClaimType = PlatformClaims.Role,
                    ValidTypes = ["at+jwt"],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        services.AddPlatformAuthorization();
        return services;
    }
}
