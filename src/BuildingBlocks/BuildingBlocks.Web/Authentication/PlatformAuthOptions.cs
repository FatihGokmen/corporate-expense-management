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
