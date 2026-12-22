using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Infrastructure.Policies;

internal sealed class PolicyTables : IEntityTypeConfiguration<Customer>, IEntityTypeConfiguration<Policy>
{
    public void Configure(EntityTypeBuilder<Customer> table)
    {
        table.ToTable("Customers");
        table.Property(customer => customer.Id).ValueGeneratedNever();
        table.HasIndex(customer => customer.UserId).IsUnique();
        table.HasOne<AppUser>().WithOne().HasForeignKey<Customer>(customer => customer.UserId).OnDelete(DeleteBehavior.Restrict);
        table.HasOne<AppUser>().WithMany().HasForeignKey(customer => customer.AgentId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Policy> table)
    {
        table.ToTable("Policies");
        table.Property(policy => policy.Id).ValueGeneratedNever();
        table.Property(policy => policy.Number).HasMaxLength(20);
        table.HasIndex(policy => policy.Number).IsUnique();
        table.Property(policy => policy.Type).HasConversion<string>().HasMaxLength(20);
        table.Property(policy => policy.Status).HasConversion<string>().HasMaxLength(20);
        table.Property(policy => policy.Premium).HasPrecision(18, 2);
        table.Property(policy => policy.CoverageLimit).HasPrecision(18, 2);
        table.Property(policy => policy.ClaimedAmount).HasPrecision(18, 2);
        table.ToTable(t => t.HasCheckConstraint(
            "CK_Policies_ClaimedAmount", "\"ClaimedAmount\" >= 0 AND \"ClaimedAmount\" <= \"CoverageLimit\""));
        table.Property(policy => policy.Version).IsConcurrencyToken();
        table.HasOne<Customer>().WithMany().HasForeignKey(policy => policy.CustomerId).OnDelete(DeleteBehavior.Restrict);
        table.HasIndex(policy => new { policy.CustomerId, policy.CreatedAt });
        table.HasIndex(policy => new { policy.Status, policy.EndDate });
    }
}
