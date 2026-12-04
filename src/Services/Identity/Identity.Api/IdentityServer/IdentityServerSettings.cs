using System.ComponentModel.DataAnnotations;

namespace Identity.Api.IdentityServer;

public sealed class IdentityServerSettings
{
    public const string SectionName = "IdentityServer";

    /// <summary>
    /// Issuer written into every token. Fixed, because clients reach the service through different
    /// addresses (gateway, container name, localhost) and the APIs must accept all of them.
    /// </summary>
    [Required]
    public string IssuerUri { get; set; } = string.Empty;

    /// <summary>Address this service uses to call its own token endpoint from the auth controller.</summary>
    [Required]
    public Uri InternalBaseAddress { get; set; } = new("http://localhost:8080");

    /// <summary>Signing keys and data protection keys. Must be a persistent volume in containers.</summary>
    [Required]
    public string KeyPath { get; set; } = "keys";

    [Range(60, 3600)]
    public int AccessTokenLifetimeSeconds { get; set; } = 900;

    [Required]
    [MinLength(16)]
    public string NotificationClientSecret { get; set; } = string.Empty;
}
