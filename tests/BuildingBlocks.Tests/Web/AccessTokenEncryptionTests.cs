using System.Security.Claims;
using System.Security.Cryptography;
using BuildingBlocks.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Tests.Web;

public sealed class AccessTokenEncryptionTests : IDisposable
{
    private const string Issuer = "http://identity";
    private const string Audience = "expense-api";

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly RsaSecurityKey _signingKey;
    private readonly AccessTokenEncryption _encryption = NewEncryption(1);
    private readonly JsonWebTokenHandler _handler = new();

    public AccessTokenEncryptionTests()
    {
        _signingKey = new RsaSecurityKey(_rsa) { KeyId = "test" };
    }

    public void Dispose() => _rsa.Dispose();

    private static AccessTokenEncryption NewEncryption(byte fill) =>
        new(new SymmetricSecurityKey(Enumerable.Repeat(fill, AccessTokenEncryption.KeySizeInBytes).ToArray()));

    private string SignedToken() => _handler.CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = Audience,
        TokenType = "at+jwt",
        Expires = DateTime.UtcNow.AddMinutes(5),
        Claims = new Dictionary<string, object> { ["sub"] = "user-1", ["tenant_id"] = "tenant-1", ["role"] = "HR" },
        SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256),
    });

    private Task<TokenValidationResult> ValidateAsApi(string token)
    {
        var parameters = AuthenticationExtensions.CreateValidationParameters(
            new PlatformAuthOptions { Authority = "http://identity:8080", ValidIssuer = Issuer }, Audience, _encryption);
        parameters.IssuerSigningKey = _signingKey;
        return _handler.ValidateTokenAsync(token, parameters);
    }

    [Fact]
    public async Task Api_accepts_encrypted_token_and_reads_its_claims()
    {
        var result = await ValidateAsApi(_encryption.Encrypt(SignedToken()));

        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal("tenant-1", result.ClaimsIdentity.FindFirst("tenant_id")?.Value);
    }

    [Fact]
    public async Task Api_rejects_token_encrypted_with_another_key()
    {
        var result = await ValidateAsApi(NewEncryption(2).Encrypt(SignedToken()));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Decrypt_returns_the_signed_token()
    {
        var signed = SignedToken();

        Assert.Equal(signed, _encryption.Decrypt(_encryption.Encrypt(signed)));
    }

    [Fact]
    public void Decrypt_fails_for_modified_ciphertext()
    {
        var parts = _encryption.Encrypt(SignedToken()).Split('.');
        var ciphertext = parts[3].ToCharArray();
        ciphertext[5] = ciphertext[5] == 'A' ? 'B' : 'A';
        parts[3] = new string(ciphertext);

        Assert.ThrowsAny<SecurityTokenException>(() => _encryption.Decrypt(string.Join('.', parts)));
    }

    [Theory]
    [InlineData("a.b.c.d.e")]
    [InlineData("....")]
    public void Decrypt_fails_with_a_token_error_for_malformed_input(string token)
    {
        Assert.Throws<SecurityTokenDecryptionFailedException>(() => _encryption.Decrypt(token));
    }

    [Fact]
    public void Only_five_part_tokens_count_as_encrypted()
    {
        var signed = SignedToken();

        Assert.False(AccessTokenEncryption.IsEncrypted(signed));
        Assert.True(AccessTokenEncryption.IsEncrypted(_encryption.Encrypt(signed)));
    }

    [Fact]
    public async Task Signed_but_unencrypted_token_is_refused_after_validation()
    {
        var signedOnly = await Validated(SignedToken());
        var encrypted = await Validated(_encryption.Encrypt(SignedToken()));

        Assert.NotNull(signedOnly.Result?.Failure);
        Assert.Null(encrypted.Result);
    }

    private async Task<TokenValidatedContext> Validated(string token)
    {
        var context = new TokenValidatedContext(
            new DefaultHttpContext(),
            new AuthenticationScheme(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler)),
            new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity("Bearer")),
            SecurityToken = (await ValidateAsApi(token)).SecurityToken,
        };

        await AuthenticationExtensions.RejectUnencryptedTokens(context);
        return context;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")]
    public void Missing_or_invalid_key_stops_startup(string? key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TokenEncryption:Key"] = key })
            .Build();

        Assert.Throws<InvalidOperationException>(() => AccessTokenEncryption.FromConfiguration(configuration));
    }
}
