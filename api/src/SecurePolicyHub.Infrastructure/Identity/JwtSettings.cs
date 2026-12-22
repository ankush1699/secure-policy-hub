using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace SecurePolicyHub.Infrastructure.Identity;

public sealed class JwtSettings
{
    public string Issuer { get; init; } = "secure-policy-hub";
    public string Audience { get; init; } = "secure-policy-hub-api";
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>A P-256 private key: PKCS#8, base64, on one line.</summary>
    public string SigningKey { get; init; } = "";
}

/// <summary>Holds the key that signs access tokens. Loaded on first use.</summary>
public sealed class JwtSigningKey : IDisposable
{
    public const string Algorithm = SecurityAlgorithms.EcdsaSha256;

    /// <summary>Marks access tokens, so no other kind of token can be used in their place.</summary>
    public const string AccessTokenType = "at+jwt";

    private readonly ECDsa _key = ECDsa.Create();

    public JwtSigningKey(JwtSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.SigningKey))
        {
            throw new InvalidOperationException("Jwt:SigningKey is not configured. Run scripts/init-env.sh.");
        }

        _key.ImportPkcs8PrivateKey(Convert.FromBase64String(settings.SigningKey), out _);
        if (_key.KeySize != 256)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be a P-256 key.");
        }

        SecurityKey = new ECDsaSecurityKey(_key);
        SecurityKey.KeyId = Base64UrlEncoder.Encode(SecurityKey.ComputeJwkThumbprint());
    }

    public ECDsaSecurityKey SecurityKey { get; }

    public void Dispose() => _key.Dispose();
}
