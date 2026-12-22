using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application.Auditing;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Auditing;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class MfaService(
    AppDbContext db,
    PasswordCheck passwords,
    MfaSecretProtector protector,
    AuditLog audit,
    TimeProvider time) : IMfaService
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private const int SecretBytes = 20;
    private const int RecoveryCodeCount = 10;
    private const int RecoveryCodeLength = 16;

    public Task<bool> IsEnabledAsync(Guid userId, CancellationToken cancellationToken) =>
        db.MfaSettings.AnyAsync(settings => settings.UserId == userId && settings.EnabledAt != null, cancellationToken);

    public async Task<MfaSetup> BeginSetupAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        // Otherwise a stolen access token would be enough to lock the real owner out for good.
        if (!await passwords.IsCorrectAsync(userId, password, cancellationToken))
        {
            throw new RuleViolationException("The password is wrong, or the account is locked for a few minutes.");
        }

        if (await IsEnabledAsync(userId, cancellationToken))
        {
            throw new RuleViolationException("Two-step sign-in is already on.");
        }

        var secret = RandomNumberGenerator.GetBytes(SecretBytes);
        var email = await db.Users.Where(user => user.Id == userId).Select(user => user.Email).SingleAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.MfaSettings.Where(settings => settings.UserId == userId && settings.EnabledAt == null).ExecuteDeleteAsync(cancellationToken);
        db.MfaSettings.Add(new MfaSettings { UserId = userId, ProtectedSecret = protector.Protect(userId, secret) });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            throw new ConflictException("The setup was started twice. Try again.");
        }

        var text = Totp.ToBase32(secret);
        return new MfaSetup(text, $"otpauth://totp/SecurePolicyHub:{Uri.EscapeDataString(email!)}?secret={text}&issuer=SecurePolicyHub");
    }

    public async Task<IReadOnlyList<string>> EnableAsync(Guid userId, Guid sessionId, string code, CancellationToken cancellationToken)
    {
        if (await IsEnabledAsync(userId, cancellationToken))
        {
            throw new RuleViolationException("Two-step sign-in is already on.");
        }

        await RequireCodeAsync(userId, code, cancellationToken);
        DateTimeOffset? now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A secret that replaced this one a moment ago has no used step yet, so it cannot be enabled unconfirmed.
        if (await db.MfaSettings
            .Where(settings => settings.UserId == userId && settings.EnabledAt == null && settings.LastUsedStep > 0)
            .ExecuteUpdateAsync(set => set.SetProperty(settings => settings.EnabledAt, now), cancellationToken) == 0)
        {
            throw new ConflictException("The setup was started again. Scan the new code.");
        }

        // Sessions that started with only a password must not stay open.
        await db.Sessions.Where(session => session.UserId == userId && session.Id != sessionId && session.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAt, now), cancellationToken);
        await MarkSessionAsync(userId, sessionId, cancellationToken);
        audit.Add("EnableMfa", Subjects.User, userId);
        var codes = await NewRecoveryCodesAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return codes;
    }

    public async Task ConfirmAsync(Guid userId, Guid sessionId, string code, CancellationToken cancellationToken)
    {
        await RequireEnabledAsync(userId, cancellationToken);
        await RequireCodeAsync(userId, code, cancellationToken);
        await MarkSessionAsync(userId, sessionId, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        await RequireEnabledAsync(userId, cancellationToken);
        await RequireCodeAsync(userId, code, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        audit.Add("ReplaceRecoveryCodes", Subjects.User, userId);
        var codes = await NewRecoveryCodesAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return codes;
    }

    public async Task DisableAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var profile = await db.UserProfiles(db.Users.Where(user => user.Id == userId)).SingleAsync(cancellationToken);
        if (profile.Role == Roles.Admin)
        {
            throw new RuleViolationException("Administrators need two-step sign-in, so it cannot be turned off.");
        }

        await RequireEnabledAsync(userId, cancellationToken);
        await RequireCodeAsync(userId, code, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.RecoveryCodes.Where(recovery => recovery.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await db.MfaSettings.Where(settings => settings.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await db.Sessions.Where(session => session.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.MfaAt, (DateTimeOffset?)null), cancellationToken);
        audit.Add("DisableMfa", Subjects.User, userId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Accepts an authenticator code or a recovery code, each of them once. Like a password attempt,
    /// the attempt is counted before the code is checked.
    /// </summary>
    public async Task<bool> VerifyAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var entered = new string([.. code.Where(char.IsAsciiLetterOrDigit)]).ToUpperInvariant();
        var accepted = await ReserveAttemptAsync(userId, cancellationToken)
            && (entered.Length == RecoveryCodeLength
                ? await UseRecoveryCodeAsync(userId, entered, cancellationToken)
                : await UseAuthenticatorCodeAsync(userId, entered, cancellationToken));
        if (accepted)
        {
            await db.MfaSettings.Where(settings => settings.UserId == userId).ExecuteUpdateAsync(set => set
                .SetProperty(settings => settings.FailedAttempts, 0)
                .SetProperty(settings => settings.LockedUntil, (DateTimeOffset?)null), cancellationToken);
            if (entered.Length == RecoveryCodeLength)
            {
                audit.Add("UseRecoveryCode", Subjects.User, userId);
            }
        }
        else
        {
            audit.Add("VerifyMfa", Subjects.User, userId, outcome: AuditOutcome.Denied);
        }

        await db.SaveChangesAsync(cancellationToken);
        return accepted;
    }

    private async Task RequireCodeAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        if (!await VerifyAsync(userId, code, cancellationToken))
        {
            throw new RuleViolationException("The code is wrong or was already used, or too many wrong codes were entered.");
        }
    }

    private async Task RequireEnabledAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!await IsEnabledAsync(userId, cancellationToken))
        {
            throw new RuleViolationException("Two-step sign-in is not on.");
        }
    }

    private async Task<bool> ReserveAttemptAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        DateTimeOffset? lockedUntil = now + LockoutDuration;
        return await db.MfaSettings
            .Where(settings => settings.UserId == userId && (settings.LockedUntil == null || settings.LockedUntil <= now))
            .ExecuteUpdateAsync(set => set
                .SetProperty(settings => settings.LockedUntil, settings => settings.FailedAttempts + 1 >= MaxFailedAttempts ? lockedUntil : null)
                .SetProperty(settings => settings.FailedAttempts, settings => settings.FailedAttempts + 1 >= MaxFailedAttempts ? 0 : settings.FailedAttempts + 1),
                cancellationToken) == 1;
    }

    private async Task<bool> UseAuthenticatorCodeAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var settings = await db.MfaSettings.AsNoTracking().SingleAsync(s => s.UserId == userId, cancellationToken);
        return Totp.FindStep(protector.Unprotect(userId, settings.ProtectedSecret), code, time.GetUtcNow()) is { } step
            && await db.MfaSettings.Where(s => s.UserId == userId && s.LastUsedStep < step)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastUsedStep, step), cancellationToken) == 1;
    }

    private async Task<bool> UseRecoveryCodeAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var hash = Hash(code);
        DateTimeOffset? now = time.GetUtcNow();
        return await db.RecoveryCodes
            .Where(recovery => recovery.UserId == userId && recovery.CodeHash == hash && recovery.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(recovery => recovery.UsedAt, now), cancellationToken) == 1;
    }

    private Task MarkSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = time.GetUtcNow();
        return db.Sessions.Where(session => session.Id == sessionId && session.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.MfaAt, now), cancellationToken);
    }

    private async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.RecoveryCodes.Where(recovery => recovery.UserId == userId).ExecuteDeleteAsync(cancellationToken);

        // 80 random bits each, so a fast hash is enough.
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => Totp.ToBase32(RandomNumberGenerator.GetBytes(10))).ToList();
        db.RecoveryCodes.AddRange(codes.Select(code => new RecoveryCode { UserId = userId, CodeHash = Hash(code) }));
        await db.SaveChangesAsync(cancellationToken);
        return [.. codes.Select(code => string.Join('-', code.Chunk(4).Select(part => new string(part))))];
    }

    private static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));
}
