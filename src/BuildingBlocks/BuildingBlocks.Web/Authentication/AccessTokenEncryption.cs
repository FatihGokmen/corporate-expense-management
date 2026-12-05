using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Web.Authentication;

/// <summary>
/// Access tokens are signed by the identity server and then encrypted (JWE, RFC 7516) with a key shared by
/// the issuer and the APIs, so a client holding a token cannot read the user, tenant or roles inside it.
/// Algorithm: direct key agreement ("dir") with AES-256-CBC + HMAC-SHA-512, which also authenticates the
/// ciphertext: a modified token fails to decrypt.
/// </summary>
public sealed class AccessTokenEncryption
{
    public const string SectionName = "TokenEncryption";

    /// <summary>A256CBC-HS512 uses a 512-bit key: 256 bits for HMAC and 256 bits for AES.</summary>
    public const int KeySizeInBytes = 64;

    /// <summary>
    /// "dir": the shared key is the content encryption key. Passed explicitly because the two-argument
    /// EncryptingCredentials constructor leaves the algorithm as "none", which the token handler refuses.
    /// </summary>
    public const string KeyManagementAlgorithm = "dir";

    private readonly JsonWebTokenHandler _handler = new();

    public AccessTokenEncryption(SymmetricSecurityKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Key.Length != KeySizeInBytes)
        {
            throw new InvalidOperationException(
                $"The token encryption key must be {KeySizeInBytes} bytes (512 bits); got {key.Key.Length}.");
        }

        Key = key;
        Credentials = new EncryptingCredentials(key, KeyManagementAlgorithm, SecurityAlgorithms.Aes256CbcHmacSha512);
    }

    public SymmetricSecurityKey Key { get; }

    public EncryptingCredentials Credentials { get; }

    /// <summary>Reads the base64 key from <c>TokenEncryption:Key</c>; startup fails when it is missing or malformed.</summary>
    public static AccessTokenEncryption FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var value = configuration[$"{SectionName}:Key"];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Missing '{SectionName}:Key' configuration.");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(value);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"'{SectionName}:Key' must be base64 encoded.", ex);
        }

        return new AccessTokenEncryption(new SymmetricSecurityKey(bytes));
    }

    public static bool IsEncrypted(string token) =>
        !string.IsNullOrEmpty(token) && token.Count(c => c == '.') == JwtConstants.JweSegmentCount - 1;

    public string Encrypt(string signedToken) => _handler.EncryptToken(signedToken, Credentials);

    /// <summary>
    /// Returns the inner signed token. The signature, issuer and lifetime are not checked here: the caller
    /// validates the returned token as it would an unencrypted one.
    /// </summary>
    /// <exception cref="SecurityTokenDecryptionFailedException">
    /// The token is malformed, was not encrypted with this key or was modified.
    /// </exception>
    public string Decrypt(string encryptedToken)
    {
        // Malformed input surfaces from the token handler as ArgumentException subclasses
        // (SecurityTokenMalformedException among them), so both families are mapped to one failure.
        try
        {
            return _handler.DecryptToken(
                new JsonWebToken(encryptedToken),
                new TokenValidationParameters { TokenDecryptionKey = Key });
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            throw new SecurityTokenDecryptionFailedException("The access token could not be decrypted.", ex);
        }
    }
}
