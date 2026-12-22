using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Claim> Claims => Set<Claim>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    internal bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    // EF Core wraps this error once or twice, depending on where it happens.
    internal static bool IsSerializationFailure(Exception? exception) => exception switch
    {
        null => false,
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } => true,
        _ => IsSerializationFailure(exception.InnerException),
    };

    // The record is built last, because EF Core cannot filter or sort by it afterwards.
    internal IQueryable<UserProfile> UserProfiles(IQueryable<AppUser> users) =>
        from user in users
        join userRole in UserRoles on user.Id equals userRole.UserId
        join role in Roles on userRole.RoleId equals role.Id
        select new UserProfile(user.Id, user.Email!, user.FullName, role.Name!);
}
