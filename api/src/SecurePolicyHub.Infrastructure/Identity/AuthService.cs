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
using SignInResult = SecurePolicyHub.Application.Auth.SignInResult;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class AuthService(
    AppDbContext db,
    UserManager<AppUser> users,
    PasswordCheck passwords,
    MfaService mfa,
    AccessTokenIssuer accessTokens,
    MfaChallenges mfaChallenges,
    AuditLog audit,
    TimeProvider time,
    ILogger<AuthService> logger) : IAuthService
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);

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

    public async Task<SignInResult?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeName(email);
        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.NormalizedUserName == normalizedEmail, cancellationToken);
        var result = await passwords.CheckAsync(user, password, cancellationToken);

        if (user is null || result != PasswordResult.Correct)
        {
            logger.LogWarning("Sign-in failed. Known user: {UserId}, result: {Result}", user?.Id, result);
            audit.Add("SignIn", Subjects.User, user?.Id, result == PasswordResult.Locked ? "Account locked" : null, AuditOutcome.Denied);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        return await mfa.IsEnabledAsync(user.Id, cancellationToken)
            ? new SignInResult(null, mfaChallenges.Issue(user.Id))
            : new SignInResult(await StartSessionAsync(user.Id, null, cancellationToken), null);
    }

    public async Task<SessionTokens?> CompleteSignInAsync(string challenge, string code, CancellationToken cancellationToken) =>
        await mfaChallenges.ReadAsync(challenge) is { } userId
        && await mfa.IsEnabledAsync(userId, cancellationToken)
        && await mfa.VerifyAsync(userId, code, cancellationToken)
            ? await StartSessionAsync(userId, time.GetUtcNow(), cancellationToken)
            : null;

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

        var tokens = await IssueTokensAsync(session, cancellationToken);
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

    private Task<SessionTokens> StartSessionAsync(Guid userId, DateTimeOffset? mfaAt, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var session = new Session { UserId = userId, CreatedAt = now, ExpiresAt = now + SessionLifetime, MfaAt = mfaAt };
        db.Sessions.Add(session);
        audit.Add("SignIn", Subjects.User, userId);
        return IssueTokensAsync(session, cancellationToken);
    }

    private async Task<SessionTokens> IssueTokensAsync(Session session, CancellationToken cancellationToken)
    {
        // Read again on every refresh, so a changed role takes effect with the next access token.
        var profile = await db.UserProfiles(db.Users.Where(u => u.Id == session.UserId)).SingleAsync(cancellationToken);
        var refreshToken = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

        db.RefreshTokens.Add(new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = Hash(refreshToken),
            CreatedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);

        var (accessToken, expiresAt) = accessTokens.Issue(session, profile.Role);
        return new SessionTokens(accessToken, expiresAt, refreshToken, session.ExpiresAt, profile,
            await mfa.IsEnabledAsync(session.UserId, cancellationToken));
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
