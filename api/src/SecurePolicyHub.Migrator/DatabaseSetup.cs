using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Migrator;

/// <summary>Brings the schema up to date and creates the first administrator. Safe to run again.</summary>
public sealed class DatabaseSetup(
    AppDbContext db, UserManager<AppUser> users, IConfiguration configuration, ILogger<DatabaseSetup> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("The database schema is up to date.");
        await CreateFirstAdminAsync(cancellationToken);
    }

    // Registration creates customers only, so the first administrator has to come from outside the API.
    private async Task CreateFirstAdminAsync(CancellationToken cancellationToken)
    {
        var email = configuration["FirstAdmin:Email"];
        var password = configuration["FirstAdmin:Password"];
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password)
            || (await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var admin = new AppUser
        {
            Id = Guid.CreateVersion7(), UserName = email, Email = email, FullName = "Administrator",
        };
        (await users.CreateAsync(admin, password)).ThrowIfFailed();
        (await users.AddToRoleAsync(admin, Roles.Admin)).ThrowIfFailed();
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Created the first administrator.");
    }
}

internal static class IdentityResults
{
    public static void ThrowIfFailed(this IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create an account: " + string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
