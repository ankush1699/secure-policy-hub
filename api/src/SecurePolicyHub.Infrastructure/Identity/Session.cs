namespace SecurePolicyHub.Infrastructure.Identity;

/// <summary>
/// One sign-in on one device. All refresh tokens issued since that sign-in belong to it, so revoking
/// this single row ends the whole token family, including a token being issued at the same moment.
/// </summary>
public sealed class Session
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid UserId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>When the second factor was last proven in this session.</summary>
    public DateTimeOffset? MfaAt { get; init; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;
}

/// <summary>Only the hash is stored, so a stolen database cannot be used to sign in.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid SessionId { get; init; }
    public required byte[] TokenHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? UsedAt { get; private set; }
}
