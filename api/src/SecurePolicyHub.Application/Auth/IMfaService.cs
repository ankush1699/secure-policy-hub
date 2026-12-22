namespace SecurePolicyHub.Application.Auth;

/// <param name="Secret">Base32, for typing into an app that cannot scan the QR code.</param>
/// <param name="Uri">The content of the QR code.</param>
public sealed record MfaSetup(string Secret, string Uri);

/// <summary>
/// The second factor: six digits from an authenticator app, or one of ten recovery codes.
/// A wrong code is a <see cref="Domain.RuleViolationException"/>.
/// </summary>
public interface IMfaService
{
    /// <summary>Creates a new secret. It counts for nothing until <see cref="EnableAsync"/> confirms it.</summary>
    Task<MfaSetup> BeginSetupAsync(Guid userId, string password, CancellationToken cancellationToken);

    /// <summary>Turns the second factor on, ends all other sessions and returns the recovery codes.</summary>
    Task<IReadOnlyList<string>> EnableAsync(Guid userId, Guid sessionId, string code, CancellationToken cancellationToken);

    /// <summary>Proves the second factor again, for actions that need a recent proof.</summary>
    Task ConfirmAsync(Guid userId, Guid sessionId, string code, CancellationToken cancellationToken);

    /// <summary>Makes the old recovery codes useless and returns new ones.</summary>
    Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(Guid userId, string code, CancellationToken cancellationToken);

    Task DisableAsync(Guid userId, string code, CancellationToken cancellationToken);
}
