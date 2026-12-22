using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace SecurePolicyHub.Infrastructure.Identity;

/// <summary>Checks a password and limits how often anyone may try.</summary>
internal sealed class PasswordCheck(AppDbContext db, IPasswordHasher<AppUser> hasher, TimeProvider time)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private static readonly AppUser Nobody = new() { Id = Guid.Empty, FullName = "" };
    private static string? _nobodysHash;

    /// <summary>For a signed-in user who has to enter the password again.</summary>
    public async Task<bool> IsCorrectAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return await CheckAsync(user, password, cancellationToken) == PasswordResult.Correct;
    }

    public async Task<PasswordResult> CheckAsync(AppUser? user, string password, CancellationToken cancellationToken)
    {
        var attemptAllowed = await ReserveAttemptAsync(user?.Id ?? Guid.Empty, cancellationToken);

        // Hashing is the slow part. It runs even for an unknown email or a locked account, so the
        // response time does not reveal which addresses have an account.
        _nobodysHash ??= hasher.HashPassword(Nobody, Guid.NewGuid().ToString());
        var matches = hasher.VerifyHashedPassword(
            user ?? Nobody, user?.PasswordHash ?? _nobodysHash, password) != PasswordVerificationResult.Failed;

        if (user is null)
        {
            return PasswordResult.Wrong;
        }

        if (!attemptAllowed)
        {
            return PasswordResult.Locked;
        }

        if (!matches)
        {
            return PasswordResult.Wrong;
        }

        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
            .SetProperty(u => u.AccessFailedCount, 0), cancellationToken);
        return PasswordResult.Correct;
    }

    /// <summary>
    /// Counts the attempt before checking the password. Counting afterwards would let many parallel
    /// guesses through before the first failure is recorded. A successful sign-in clears the count.
    /// </summary>
    private async Task<bool> ReserveAttemptAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        DateTimeOffset? lockedUntil = now + LockoutDuration;

        return await db.Users
            .Where(user => user.Id == userId && (user.LockoutEnd == null || user.LockoutEnd <= now))
            .ExecuteUpdateAsync(set => set
                .SetProperty(user => user.LockoutEnd, user => user.AccessFailedCount + 1 >= MaxFailedAttempts ? lockedUntil : null)
                .SetProperty(user => user.AccessFailedCount, user => user.AccessFailedCount + 1 >= MaxFailedAttempts ? 0 : user.AccessFailedCount + 1),
                cancellationToken) == 1;
    }
}

internal enum PasswordResult
{
    Correct,
    Wrong,
    Locked,
}
