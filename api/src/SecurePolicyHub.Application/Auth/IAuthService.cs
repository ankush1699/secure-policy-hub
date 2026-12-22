namespace SecurePolicyHub.Application.Auth;

public interface IAuthService
{
    /// <summary>Creates a customer account. There is no way to ask for another role.</summary>
    Task<RegistrationResult> RegisterAsync(string email, string password, string fullName, CancellationToken cancellationToken);

    /// <summary>Returns null for an unknown email, a wrong password and a locked account alike.</summary>
    Task<SignInResult?> SignInAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>The second step of a sign-in. Returns null for a wrong or used code and for an expired challenge alike.</summary>
    Task<SessionTokens?> CompleteSignInAsync(string challenge, string code, CancellationToken cancellationToken);

    /// <summary>Swaps a refresh token for a new pair. Using a token twice ends the whole session.</summary>
    Task<SessionTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    Task SignOutAsync(string refreshToken, CancellationToken cancellationToken);

    Task<UserProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record UserProfile(Guid Id, string Email, string FullName, string Role);

public sealed record SessionTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserProfile User,
    bool MfaEnabled);

/// <summary>Either the tokens of a new session, or a challenge to answer with a second factor.</summary>
public sealed record SignInResult(SessionTokens? Tokens, string? MfaChallenge);

/// <summary>Errors are grouped by the field they belong to. No errors means success.</summary>
public sealed record RegistrationResult(IReadOnlyDictionary<string, string[]> Errors)
{
    public static readonly RegistrationResult Success = new(new Dictionary<string, string[]>());

    public bool Succeeded => Errors.Count == 0;

    public static RegistrationResult Failed(string field, params string[] messages) =>
        new(new Dictionary<string, string[]> { [field] = messages });
}
