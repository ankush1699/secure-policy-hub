using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SecurePolicyHub.Application.Auditing;

namespace SecurePolicyHub.Infrastructure.Auditing;

/// <summary>One line of the audit log. Holds IDs, never names, addresses, tokens or free text from users.</summary>
public sealed class AuditEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Who did it, according to the validated token.</summary>
    public Guid? UserId { get; init; }

    public required string Action { get; init; }
    public string? SubjectType { get; init; }
    public Guid? SubjectId { get; init; }
    public AuditOutcome Outcome { get; init; }
    public string? Details { get; init; }
    public string? CorrelationId { get; init; }
}

internal sealed class AuditTables : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> table)
    {
        // No foreign keys: the log has to stay readable whatever happens to the records it mentions.
        table.ToTable("AuditEvents");
        table.Property(entry => entry.Id).ValueGeneratedNever();
        table.Property(entry => entry.Action).HasMaxLength(100);
        table.Property(entry => entry.SubjectType).HasMaxLength(20);
        table.Property(entry => entry.Outcome).HasConversion<string>().HasMaxLength(20);
        table.Property(entry => entry.Details).HasMaxLength(200);
        table.Property(entry => entry.CorrelationId).HasMaxLength(64);
        table.HasIndex(entry => new { entry.OccurredAt, entry.Id });
        table.HasIndex(entry => new { entry.Outcome, entry.OccurredAt, entry.Id });
        table.HasIndex(entry => new { entry.UserId, entry.OccurredAt });
    }
}
