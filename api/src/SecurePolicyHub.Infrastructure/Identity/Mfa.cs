using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SecurePolicyHub.Infrastructure.Identity;

/// <summary>A user's second factor. It has its own failure count, so a correct password does not reset it.</summary>
public sealed class MfaSettings
{
    public required Guid UserId { get; init; }

    /// <summary>Encrypted. A hash would not do, because the secret is needed to calculate the codes.</summary>
    public required byte[] ProtectedSecret { get; init; }

    /// <summary>Null while the user has not yet entered a first code.</summary>
    public DateTimeOffset? EnabledAt { get; private set; }

    /// <summary>The 30-second step of the last accepted code. Only later codes are accepted.</summary>
    public long LastUsedStep { get; private set; }

    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
}

/// <summary>For a lost phone. Works once. Only the hash is stored.</summary>
public sealed class RecoveryCode
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid UserId { get; init; }
    public required byte[] CodeHash { get; init; }
    public DateTimeOffset? UsedAt { get; private set; }
}

internal sealed class MfaTables : IEntityTypeConfiguration<MfaSettings>, IEntityTypeConfiguration<RecoveryCode>
{
    public void Configure(EntityTypeBuilder<MfaSettings> table)
    {
        table.ToTable("MfaSettings");
        table.HasKey(settings => settings.UserId);
        table.Property(settings => settings.ProtectedSecret).HasMaxLength(100);
        table.HasOne<AppUser>().WithOne().HasForeignKey<MfaSettings>(settings => settings.UserId);
    }

    public void Configure(EntityTypeBuilder<RecoveryCode> table)
    {
        table.ToTable("RecoveryCodes");
        table.Property(code => code.Id).ValueGeneratedNever();
        table.Property(code => code.CodeHash).HasMaxLength(32);
        table.HasIndex(code => new { code.UserId, code.CodeHash }).IsUnique();
        table.HasOne<AppUser>().WithMany().HasForeignKey(code => code.UserId);
    }
}

public sealed class MfaOptions
{
    /// <summary>256 random bits, base64.</summary>
    public string EncryptionKey { get; init; } = "";
}

/// <summary>
/// Encrypts authenticator secrets with AES-256-GCM. The key is in the configuration, not in the
/// database, so a stolen database alone does not contain usable secrets.
/// </summary>
public sealed class MfaSecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public MfaSecretProtector(MfaOptions options)
    {
        _key = Convert.FromBase64String(options.EncryptionKey);
        if (_key.Length != 32)
        {
            throw new InvalidOperationException("Mfa:EncryptionKey must be 32 bytes in base64. Run scripts/init-env.sh.");
        }
    }

    /// <summary>The user ID is part of the check, so a secret copied to another user's row does not decrypt.</summary>
    public byte[] Protect(Guid userId, byte[] secret)
    {
        var result = new byte[NonceSize + TagSize + secret.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, secret, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize), userId.ToByteArray());
        return result;
    }

    public byte[] Unprotect(Guid userId, byte[] value)
    {
        var secret = new byte[value.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(
            value.AsSpan(0, NonceSize), value.AsSpan(NonceSize + TagSize), value.AsSpan(NonceSize, TagSize), secret, userId.ToByteArray());
        return secret;
    }
}
