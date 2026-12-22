using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Api.Security;

internal sealed class JwtBearerSetup(JwtSettings settings, JwtSigningKey key) : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(string? name, JwtBearerOptions options)
    {
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = key.SecurityKey,

            // The token's own header must never choose how it is checked.
            ValidAlgorithms = [JwtSigningKey.Algorithm],
            ValidTypes = [JwtSigningKey.AccessTokenType],
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = TokenClaims.UserId,
            RoleClaimType = TokenClaims.Role,
        };
    }

    public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);
}
