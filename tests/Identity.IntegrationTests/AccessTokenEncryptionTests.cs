using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BuildingBlocks.Web.Authentication;
using Identity.Infrastructure.Persistence.Seed;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Identity.IntegrationTests;

public class AccessTokenEncryptionTests(TokenTestsFixture fixture) : IClassFixture<TokenTestsFixture>
{
    private IdentityApiFactory Factory => fixture.Factory;

    private async Task<string> AccessToken() =>
        (await Factory.LoginAsync("acme", "ayse@demo.com")).GetProperty("accessToken").GetString()!;

    private async Task<HttpStatusCode> GetMe(string token)
    {
        var client = Factory.CreateExternalClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.GetAsync("/api/v1/users/me")).StatusCode;
    }

    [Fact]
    public async Task Access_token_is_encrypted_and_its_claims_cannot_be_read()
    {
        var token = await AccessToken();

        var jwe = new JsonWebToken(token);
        Assert.True(jwe.IsEncrypted);
        Assert.Equal("dir", jwe.Alg);
        Assert.Equal("A256CBC-HS512", jwe.Enc);

        var readable = string.Join("|", token.Split('.').Select(TryDecode));
        Assert.DoesNotContain("tenant_id", readable, StringComparison.Ordinal);
        Assert.DoesNotContain(SeedIds.AcmeTenant.ToString(), readable, StringComparison.Ordinal);
        Assert.DoesNotContain(SeedIds.AcmeAyse.ToString(), readable, StringComparison.Ordinal);
        Assert.DoesNotContain("Personnel", readable, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Encrypted_token_is_accepted_by_the_users_api()
    {
        Assert.Equal(HttpStatusCode.OK, await GetMe(await AccessToken()));
    }

    [Fact]
    public async Task Modified_token_is_rejected()
    {
        var parts = (await AccessToken()).Split('.');
        var ciphertext = parts[3].ToCharArray();
        ciphertext[10] = ciphertext[10] == 'A' ? 'B' : 'A';
        parts[3] = new string(ciphertext);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(string.Join('.', parts)));
    }

    [Theory]
    [InlineData("a.b.c.d.e")]
    [InlineData("....")]
    public async Task Malformed_five_part_token_is_rejected(string token)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(token));
    }

    [Fact]
    public async Task Signed_but_unencrypted_token_is_rejected()
    {
        var signed = IdentityApiFactory.Encryption.Decrypt(await AccessToken());

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(signed));
    }

    [Fact]
    public async Task Token_encrypted_with_another_key_is_rejected()
    {
        var signed = IdentityApiFactory.Encryption.Decrypt(await AccessToken());
        var otherKey = new AccessTokenEncryption(new SymmetricSecurityKey(new byte[AccessTokenEncryption.KeySizeInBytes]));

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(otherKey.Encrypt(signed)));
    }

    private static string TryDecode(string segment)
    {
        try
        {
            return Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(segment));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}
