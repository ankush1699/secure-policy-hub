using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API2:2023. Each token is correct except for one thing, so each check is proven alone.</summary>
public class ForgedTokenTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_correct_token_is_accepted() => Assert.Equal(HttpStatusCode.OK, await CallAsync(await TokenAsync()));

    [Fact]
    public async Task A_token_signed_with_another_key_is_refused()
    {
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(
            token => token.SigningCredentials = new(new ECDsaSecurityKey(otherKey), SecurityAlgorithms.EcdsaSha256))));
    }

    [Fact]
    public async Task An_unsigned_token_is_refused()
    {
        var parts = (await TokenAsync()).Split('.');
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"at+jwt"}""");

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync($"{header}.{parts[1]}."));
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync($"{header}.{parts[1]}.{parts[2]}"));
    }

    [Fact]
    public async Task The_public_key_cannot_be_used_as_a_shared_secret()
    {
        var publicKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(api.SigningKey.ExportSubjectPublicKeyInfoPem()));

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(
            token => token.SigningCredentials = new(publicKey, SecurityAlgorithms.HmacSha256))));
    }

    [Fact]
    public async Task A_changed_role_breaks_the_signature()
    {
        var parts = (await TokenAsync()).Split('.');
        var payload = Base64UrlEncoder.Decode(parts[1]).Replace(Roles.Customer, Roles.Admin);

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync($"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}"));
    }

    [Fact]
    public async Task A_token_for_another_audience_is_refused() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(token => token.Audience = "another-api")));

    [Fact]
    public async Task A_token_from_another_issuer_is_refused() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(token => token.Issuer = "another-issuer")));

    [Fact]
    public async Task A_token_of_another_type_is_refused() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(token => token.TokenType = "JWT")));

    [Fact]
    public async Task An_expired_token_is_refused() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(await TokenAsync(token =>
        {
            token.IssuedAt = token.NotBefore = DateTime.UtcNow.AddMinutes(-20);
            token.Expires = DateTime.UtcNow.AddMinutes(-1);
        })));

    private async Task<string> TokenAsync(Action<SecurityTokenDescriptor>? change = null)
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var token = new SecurityTokenDescriptor
        {
            Issuer = "secure-policy-hub",
            Audience = "secure-policy-hub-api",
            TokenType = "at+jwt",
            IssuedAt = DateTime.UtcNow,
            NotBefore = DateTime.UtcNow,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = user.Id.ToString(), ["role"] = Roles.Customer },
            SigningCredentials = new(new ECDsaSecurityKey(api.SigningKey), SecurityAlgorithms.EcdsaSha256),
        };
        change?.Invoke(token);
        return new JsonWebTokenHandler().CreateToken(token);
    }

    private async Task<HttpStatusCode> CallAsync(string token)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.GetAsync("/api/v1/auth/me")).StatusCode;
    }
}
