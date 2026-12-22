namespace SecurePolicyHub.Application.Auditing;

public enum AuditOutcome
{
    Succeeded,
    Denied,
}

public sealed record AuditFilter(AuditOutcome? Outcome, Guid? UserId);

/// <summary>UserId and UserName are null if nobody was signed in, as with a failed login.</summary>
public sealed record AuditEntry(
    Guid Id, DateTimeOffset OccurredAt, Guid? UserId, string? UserName, string Action, string? SubjectType, Guid? SubjectId,
    string? SubjectName, AuditOutcome Outcome, string? Details, string? CorrelationId);

public interface IAuditLog
{
    Task<PagedResult<AuditEntry>> ListAsync(AuditFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Records that the caller asked for something they may not do or see.</summary>
    Task RecordDeniedAsync(string action, Guid? subjectId, CancellationToken cancellationToken);
}
