using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Infrastructure.Identity;

internal sealed class IdentityTables :
    IEntityTypeConfiguration<AppUser>,
    IEntityTypeConfiguration<IdentityRole<Guid>>,
    IEntityTypeConfiguration<IdentityUserRole<Guid>>,
    IEntityTypeConfiguration<IdentityUserClaim<Guid>>,
    IEntityTypeConfiguration<IdentityUserLogin<Guid>>,
    IEntityTypeConfiguration<IdentityUserToken<Guid>>,
    IEntityTypeConfiguration<IdentityRoleClaim<Guid>>,
    IEntityTypeConfiguration<Session>,
    IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<AppUser> table)
    {
        table.ToTable("Users");
        table.Property(user => user.FullName).HasMaxLength(100);
    }

    public void Configure(EntityTypeBuilder<IdentityRole<Guid>> table)
    {
        table.ToTable("Roles");

        // Fixed IDs, so that every database has the same roles.
        table.HasData(Roles.All.Select((name, index) => new IdentityRole<Guid>
        {
            Id = new Guid($"00000000-0000-0000-0000-00000000000{index + 1}"),
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            ConcurrencyStamp = name,
        }));
    }

    public void Configure(EntityTypeBuilder<IdentityUserRole<Guid>> table)
    {
        table.ToTable("UserRoles");

        // Identity allows several roles per user. This application allows one.
        table.HasIndex(userRole => userRole.UserId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> table) => table.ToTable("UserClaims");

    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> table) => table.ToTable("UserLogins");

    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> table) => table.ToTable("UserTokens");

    public void Configure(EntityTypeBuilder<IdentityRoleClaim<Guid>> table) => table.ToTable("RoleClaims");

    public void Configure(EntityTypeBuilder<Session> table)
    {
        table.ToTable("Sessions");
        table.Property(session => session.Id).ValueGeneratedNever();
        table.HasOne<AppUser>().WithMany().HasForeignKey(session => session.UserId);
    }

    public void Configure(EntityTypeBuilder<RefreshToken> table)
    {
        table.ToTable("RefreshTokens");
        table.Property(token => token.Id).ValueGeneratedNever();
        table.Property(token => token.TokenHash).HasMaxLength(32);
        table.HasIndex(token => token.TokenHash).IsUnique();
        table.HasOne<Session>().WithMany().HasForeignKey(token => token.SessionId);
    }
}
