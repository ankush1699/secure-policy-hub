using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Auditing;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class UserAdministration(
    AppDbContext db, UserManager<AppUser> users, AuditLog audit, TimeProvider time) : IUserAdministration
{
    private const int MaxAttempts = 5;

    public async Task<PagedResult<UserProfile>> ListAsync(string? role, PageRequest page, CancellationToken cancellationToken)
    {
        var matching = role is null
            ? db.Users
            : db.Users.Where(user => db.UserRoles.Any(userRole => userRole.UserId == user.Id
                && db.Roles.Any(r => r.Id == userRole.RoleId && r.Name == role)));
        var ordered = matching.OrderBy(user => user.Email).ThenBy(user => user.Id).Skip(page.Skip).Take(page.PageSize);
        var items = (await db.UserProfiles(ordered).ToListAsync(cancellationToken)).OrderBy(user => user.Email).ToList();
        return new PagedResult<UserProfile>(items, page.Page, page.PageSize, await matching.CountAsync(cancellationToken));
    }

    public async Task<bool> ChangeRoleAsync(Guid actingUserId, Guid userId, string role, CancellationToken cancellationToken)
    {
        if (actingUserId == userId)
        {
            throw new RuleViolationException("You cannot change your own role.");
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // Serializable, because "is another admin left?" depends on rows that a parallel request may
                // be changing. If two such requests overlap, the database cancels one of them.
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                return await ChangeRoleAsync(userId, role, transaction, cancellationToken);
            }
            catch (Exception exception) when (exception.IsTransactionConflict())
            {
                if (attempt == MaxAttempts)
                {
                    throw new ConflictException("Several role changes happened at the same moment. Reload and try again.");
                }

                // Everything is read again. The pause differs, so that the same two do not collide again.
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(10, 50) * attempt, cancellationToken);
            }
        }
    }

    private async Task<bool> ChangeRoleAsync(
        Guid userId, string role, IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var before = await users.GetRolesAsync(user);
        (await users.RemoveFromRolesAsync(user, before)).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();

        if (role == Roles.Customer && !await db.Customers.AnyAsync(customer => customer.UserId == userId, cancellationToken))
        {
            db.Customers.Add(Customer.For(userId));
        }

        audit.Add("ChangeRole", Subjects.User, userId, $"{string.Join(", ", before)} to {role}");
        await db.SaveChangesAsync(cancellationToken);

        if (!await db.UserRoles.AnyAsync(userRole => db.Roles.Any(
            r => r.Id == userRole.RoleId && r.Name == Roles.Admin), cancellationToken))
        {
            throw new RuleViolationException("The last administrator must stay an administrator.");
        }

        var now = time.GetUtcNow();
        await db.Sessions.Where(session => session.UserId == userId && session.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
