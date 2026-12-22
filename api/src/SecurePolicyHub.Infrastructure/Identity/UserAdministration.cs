using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class UserAdministration(AppDbContext db, UserManager<AppUser> users, TimeProvider time) : IUserAdministration
{
    public async Task<PagedResult<UserProfile>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var ordered = db.Users.OrderBy(user => user.Email).ThenBy(user => user.Id).Skip(page.Skip).Take(page.PageSize);
        var items = (await db.UserProfiles(ordered).ToListAsync(cancellationToken)).OrderBy(user => user.Email).ToList();
        return new PagedResult<UserProfile>(items, page.Page, page.PageSize, await db.Users.CountAsync(cancellationToken));
    }

    public async Task<bool> ChangeRoleAsync(Guid actingUserId, Guid userId, string role, CancellationToken cancellationToken)
    {
        if (actingUserId == userId)
        {
            throw new RuleViolationException("You cannot change your own role.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        (await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user))).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();

        var now = time.GetUtcNow();
        await db.Sessions.Where(session => session.UserId == userId && session.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
