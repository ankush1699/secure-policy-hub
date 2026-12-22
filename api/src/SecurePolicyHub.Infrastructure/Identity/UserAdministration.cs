using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class UserAdministration(AppDbContext db, UserManager<AppUser> users, TimeProvider time) : IUserAdministration
{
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

        try
        {
            // Serializable, because "is another admin left?" depends on rows that a parallel request may
            // be changing. If two such requests overlap, the database cancels one of them.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            return await ChangeRoleAsync(userId, role, transaction, cancellationToken);
        }
        catch (Exception exception) when (AppDbContext.IsSerializationFailure(exception))
        {
            throw new ConflictException("Another role change happened at the same moment. Reload and try again.");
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

        (await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user))).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();

        if (role == Roles.Customer && !await db.Customers.AnyAsync(customer => customer.UserId == userId, cancellationToken))
        {
            db.Customers.Add(Customer.For(userId));
            await db.SaveChangesAsync(cancellationToken);
        }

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
