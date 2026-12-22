using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SecurePolicyHub.Infrastructure.Identity;

public static class TokenClaims
{
    public const string UserId = "sub";
    public const string Role = "role";
    public const string SessionId = "sid";
}

internal sealed class AccessTokenIssuer(JwtSettings settings, JwtSigningKey key, TimeProvider time)
{
    public (string Token, DateTimeOffset ExpiresAt) Issue(Guid userId, string role, Guid sessionId)
    {
        var now = time.GetUtcNow();
        var expiresAt = now + settings.AccessTokenLifetime;

        // Anyone can read a JWT, so it holds identifiers only: no name and no email.
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            TokenType = JwtSigningKey.AccessTokenType,
            Subject = new ClaimsIdentity(
            [
                new Claim(TokenClaims.UserId, userId.ToString()),
                new Claim(TokenClaims.Role, role),
                new Claim(TokenClaims.SessionId, sessionId.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(key.SecurityKey, JwtSigningKey.Algorithm),
        });

        return (token, expiresAt);
    }
}
