using System.Globalization;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SecurePolicyHub.Infrastructure.Identity;

public static class TokenClaims
{
    public const string UserId = "sub";
    public const string Role = "role";
    public const string SessionId = "sid";

    /// <summary>When the second factor was last proven, in seconds since 1970. Missing if it was not.</summary>
    public const string MfaAt = "mfa_at";
}

internal sealed class AccessTokenIssuer(JwtSettings settings, JwtSigningKey key, TimeProvider time)
{
    public (string Token, DateTimeOffset ExpiresAt) Issue(Session session, string role)
    {
        var now = time.GetUtcNow();
        var expiresAt = now + settings.AccessTokenLifetime;

        List<Claim> claims =
        [
            new(TokenClaims.UserId, session.UserId.ToString()),
            new(TokenClaims.Role, role),
            new(TokenClaims.SessionId, session.Id.ToString()),
        ];
        if (session.MfaAt is { } mfaAt)
        {
            claims.Add(new(TokenClaims.MfaAt, mfaAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        }

        // Anyone can read a JWT, so it holds identifiers only: no name and no email.
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            TokenType = JwtSigningKey.AccessTokenType,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(key.SecurityKey, JwtSigningKey.Algorithm),
        });

        return (token, expiresAt);
    }
}
