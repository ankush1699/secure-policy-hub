namespace SecurePolicyHub.Application.Auth;

public interface IAuthService
{
    /// <summary>Creates a customer account. There is no way to ask for another role.</summary>
    Task<RegistrationResult> RegisterAsync(string email, string password, string fullName, CancellationToken cancellationToken);

    /// <summary>Returns null for an unknown email, a wrong password and a locked account alike.</summary>
    Task<SessionTokens?> SignInAsync(string email, string password, CancellationToken cancellationToken);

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
    UserProfile User);

/// <summary>Errors are grouped by the field they belong to. No errors means success.</summary>
public sealed record RegistrationResult(IReadOnlyDictionary<string, string[]> Errors)
{
    public static readonly RegistrationResult Success = new(new Dictionary<string, string[]>());

    public bool Succeeded => Errors.Count == 0;

    public static RegistrationResult Failed(string field, params string[] messages) =>
        new(new Dictionary<string, string[]> { [field] = messages });
}
