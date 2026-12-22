using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SecurePolicyHub.Application.Auditing;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Auditing;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class AuthService(
    AppDbContext db,
    UserManager<AppUser> users,
    IPasswordHasher<AppUser> hasher,
    AccessTokenIssuer accessTokens,
    AuditLog audit,
    TimeProvider time,
    ILogger<AuthService> logger) : IAuthService
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);

    private static readonly AppUser Nobody = new() { Id = Guid.Empty, FullName = "" };
    private static string? _nobodysHash;

    public async Task<RegistrationResult> RegisterAsync(
        string email, string password, string fullName, CancellationToken cancellationToken)
    {
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            FullName = fullName.Trim(),
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return ToFailure(created);
            }
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            // Two registrations for one address at the same time: the unique index lets one through.
            return EmailTaken();
        }

        db.Customers.Add(Customer.For(user.Id));
        audit.Add("Register", Subjects.User, user.Id);
        (await users.AddToRoleAsync(user, Roles.Customer)).ThrowIfFailed();
        await transaction.CommitAsync(cancellationToken);
        return RegistrationResult.Success;
    }

    public async Task<SessionTokens?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeName(email);
        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.NormalizedUserName == normalizedEmail, cancellationToken);

        var attemptAllowed = await ReserveAttemptAsync(user?.Id ?? Guid.Empty, cancellationToken);

        // Hashing is the slow part. It runs even for an unknown email or a locked account, so the
        // response time does not reveal which addresses have an account.
        _nobodysHash ??= hasher.HashPassword(Nobody, Guid.NewGuid().ToString());
        var passwordMatches = hasher.VerifyHashedPassword(
            user ?? Nobody, user?.PasswordHash ?? _nobodysHash, password) != PasswordVerificationResult.Failed;

        if (user is null || !attemptAllowed || !passwordMatches)
        {
            logger.LogWarning("Sign-in failed. Known user: {UserId}, locked: {Locked}", user?.Id, user is not null && !attemptAllowed);
            audit.Add("SignIn", Subjects.User, user?.Id, attemptAllowed || user is null ? null : "Account locked", AuditOutcome.Denied);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        await ClearFailedAttemptsAsync(user.Id, cancellationToken);
        audit.Add("SignIn", Subjects.User, user.Id);
        return await StartSessionAsync(user, cancellationToken);
    }

    public async Task<SessionTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);
        var now = time.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // The database decides who is first: of two simultaneous requests, one updates the row and
        // the other finds it already used.
        var firstUse = await db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.UsedAt, now), cancellationToken) == 1;

        var session = await db.RefreshTokens
            .Where(token => token.TokenHash == hash)
            .Join(db.Sessions, token => token.SessionId, session => session.Id, (_, session) => session)
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null || !session.IsActive(now))
        {
            return null;
        }

        if (!firstUse)
        {
            // Two parties hold the same token and there is no way to tell which one is the thief.
            await RevokeAsync(session.Id, now, cancellationToken);
            audit.Add("ReuseRefreshToken", Subjects.User, session.UserId, "Session ended", AuditOutcome.Denied);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogWarning("Refresh token used twice. Session {SessionId} of user {UserId} revoked", session.Id, session.UserId);
            return null;
        }

        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == session.UserId, cancellationToken);
        var tokens = await IssueTokensAsync(user, session, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return tokens;
    }

    public async Task SignOutAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);
        var session = await db.RefreshTokens
            .Where(token => token.TokenHash == hash)
            .Join(db.Sessions, token => token.SessionId, session => session.Id, (_, session) => session)
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (session is not null)
        {
            await RevokeAsync(session.Id, time.GetUtcNow(), cancellationToken);
            audit.Add("SignOut", Subjects.User, session.UserId);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public Task<UserProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserProfiles(db.Users.Where(user => user.Id == userId)).SingleOrDefaultAsync(cancellationToken);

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

    private Task ClearFailedAttemptsAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.Where(user => user.Id == userId).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.LockoutEnd, (DateTimeOffset?)null)
            .SetProperty(user => user.AccessFailedCount, 0), cancellationToken);

    private async Task<SessionTokens> StartSessionAsync(AppUser user, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var session = new Session { UserId = user.Id, CreatedAt = now, ExpiresAt = now + SessionLifetime };
        db.Sessions.Add(session);
        return await IssueTokensAsync(user, session, cancellationToken);
    }

    private async Task<SessionTokens> IssueTokensAsync(AppUser user, Session session, CancellationToken cancellationToken)
    {
        // Read again on every refresh, so a changed role takes effect with the next access token.
        var profile = await db.UserProfiles(db.Users.Where(u => u.Id == user.Id)).SingleAsync(cancellationToken);
        var refreshToken = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

        db.RefreshTokens.Add(new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = Hash(refreshToken),
            CreatedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);

        var (accessToken, expiresAt) = accessTokens.Issue(user.Id, profile.Role, session.Id);
        return new SessionTokens(accessToken, expiresAt, refreshToken, session.ExpiresAt, profile);
    }

    private Task RevokeAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Sessions.Where(session => session.Id == sessionId && session.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAt, now), cancellationToken);

    // A fast hash is enough here. Slow hashes protect guessable passwords; this input is 256 random bits.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static RegistrationResult EmailTaken() =>
        RegistrationResult.Failed("email", "This email address cannot be used. If you have an account, sign in instead.");

    private static RegistrationResult ToFailure(IdentityResult result)
    {
        var passwordErrors = result.Errors.Where(error => error.Code.StartsWith("Password", StringComparison.Ordinal))
            .Select(error => error.Description).ToArray();
        return passwordErrors.Length > 0 ? RegistrationResult.Failed("password", passwordErrors) : EmailTaken();
    }
}

internal static class IdentityResultExtensions
{
    public static void ThrowIfFailed(this IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
        }
    }
}
