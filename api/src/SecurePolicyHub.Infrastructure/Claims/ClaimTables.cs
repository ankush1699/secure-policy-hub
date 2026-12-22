using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Infrastructure.Claims;

internal sealed class ClaimTables :
    IEntityTypeConfiguration<Claim>, IEntityTypeConfiguration<ClaimApproval>, IEntityTypeConfiguration<ClaimDocument>
{
    public void Configure(EntityTypeBuilder<Claim> table)
    {
        table.ToTable("Claims");
        table.Property(claim => claim.Id).ValueGeneratedNever();
        table.Property(claim => claim.Number).HasMaxLength(20);
        table.HasIndex(claim => claim.Number).IsUnique();
        table.Property(claim => claim.Description).HasMaxLength(2000);
        table.Property(claim => claim.Amount).HasPrecision(18, 2);
        table.Property(claim => claim.Status).HasConversion<string>().HasMaxLength(20);
        table.Property(claim => claim.IdempotencyKey).HasMaxLength(64);
        table.Property(claim => claim.RequestHash).HasMaxLength(32);
        table.Property(claim => claim.Version).IsConcurrencyToken();
        table.HasOne<Policy>().WithMany().HasForeignKey(claim => claim.PolicyId).OnDelete(DeleteBehavior.Restrict);
        table.HasOne<Customer>().WithMany().HasForeignKey(claim => claim.CustomerId).OnDelete(DeleteBehavior.Restrict);
        table.HasOne<AppUser>().WithMany().HasForeignKey(claim => claim.AdjusterId).OnDelete(DeleteBehavior.Restrict);
        table.HasIndex(claim => new { claim.CustomerId, claim.IdempotencyKey }).IsUnique();
        table.HasIndex(claim => new { claim.Status, claim.SubmittedAt });
    }

    public void Configure(EntityTypeBuilder<ClaimApproval> table)
    {
        table.ToTable("ClaimApprovals");
        table.Property(approval => approval.Id).ValueGeneratedNever();
        table.Property(approval => approval.Decision).HasConversion<string>().HasMaxLength(20);
        table.Property(approval => approval.Reason).HasMaxLength(500);
        table.HasOne<Claim>().WithMany(claim => claim.Approvals).HasForeignKey(approval => approval.ClaimId);
        table.HasOne<AppUser>().WithMany().HasForeignKey(approval => approval.AdjusterId).OnDelete(DeleteBehavior.Restrict);

        // The two-person rule once more, in the database: nobody can decide twice on one claim.
        table.HasIndex(approval => new { approval.ClaimId, approval.AdjusterId }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<ClaimDocument> table)
    {
        table.ToTable("ClaimDocuments");
        table.Property(document => document.Id).ValueGeneratedNever();
        table.Property(document => document.FileName).HasMaxLength(100);
        table.Property(document => document.ContentType).HasMaxLength(50);
        table.Property(document => document.StorageName).HasMaxLength(32);
        table.HasOne<Claim>().WithMany(claim => claim.Documents).HasForeignKey(document => document.ClaimId);
    }
}
