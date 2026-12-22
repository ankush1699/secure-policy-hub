using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SecurePolicyHub.Infrastructure.Identity;

/// <summary>
/// Proof that the password was right, for the few minutes until the second step. Its type and audience
/// differ from an access token, so it opens nothing else.
/// </summary>
internal sealed class MfaChallenges(JwtSettings settings, JwtSigningKey key, TimeProvider time)
{
    private const string TokenType = "mfa+jwt";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly string _audience = settings.Issuer + "-mfa";

    public string Issue(Guid userId)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = _audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            TokenType = TokenType,
            Claims = new Dictionary<string, object> { [TokenClaims.UserId] = userId.ToString() },
            SigningCredentials = new SigningCredentials(key.SecurityKey, JwtSigningKey.Algorithm),
        });
    }

    public async Task<Guid?> ReadAsync(string challenge)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(challenge, new TokenValidationParameters
        {
            IssuerSigningKey = key.SecurityKey,
            ValidAlgorithms = [JwtSigningKey.Algorithm],
            ValidTypes = [TokenType],
            ValidIssuer = settings.Issuer,
            ValidAudience = _audience,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.Zero,
        });
        return result.IsValid && result.Claims.TryGetValue(TokenClaims.UserId, out var id) && Guid.TryParse(id as string, out var userId)
            ? userId
            : null;
    }
}
