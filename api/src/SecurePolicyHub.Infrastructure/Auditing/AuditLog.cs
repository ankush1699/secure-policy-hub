using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Auditing;

namespace SecurePolicyHub.Infrastructure.Auditing;

internal sealed class AuditLog(AppDbContext db, IRequestContext request, TimeProvider time) : IAuditLog
{
    /// <summary>
    /// Adds an event to the current unit of work. It is saved together with the change it describes,
    /// so there is never one without the other.
    /// </summary>
    public void Add(
        string action, string? subjectType, Guid? subjectId, string? details = null, AuditOutcome outcome = AuditOutcome.Succeeded) =>
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = time.GetUtcNow(),
            UserId = request.Caller?.UserId,
            Action = action,
            SubjectType = subjectType,
            SubjectId = subjectId,
            Outcome = outcome,
            Details = details,
            CorrelationId = request.CorrelationId,
        });

    public async Task RecordDeniedAsync(string action, Guid? subjectId, CancellationToken cancellationToken)
    {
        Add(action, null, subjectId, outcome: AuditOutcome.Denied);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<AuditEntry>> ListAsync(AuditFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var events = db.AuditEvents.AsNoTracking()
            .Where(entry => filter.Outcome == null || entry.Outcome == filter.Outcome)
            .Where(entry => filter.UserId == null || entry.UserId == filter.UserId);
        var rows = await events.OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => entry.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);

        var people = rows.Select(entry => entry.UserId)
            .Concat(rows.Where(entry => entry.SubjectType == Subjects.User).Select(entry => entry.SubjectId))
            .OfType<Guid>().Distinct().ToList();
        var names = await db.Users.Where(user => people.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return new PagedResult<AuditEntry>(
            [.. rows.Select(entry => new AuditEntry(
                entry.Id, entry.OccurredAt, entry.UserId, NameOf(entry.UserId), entry.Action, entry.SubjectType, entry.SubjectId,
                entry.SubjectType == Subjects.User ? NameOf(entry.SubjectId) : null, entry.Outcome, entry.Details, entry.CorrelationId))],
            page.Page, page.PageSize, await events.CountAsync(cancellationToken));

        string? NameOf(Guid? id) => id is { } known ? names.GetValueOrDefault(known) : null;
    }
}

internal static class Subjects
{
    public const string User = "User";
    public const string Customer = "Customer";
    public const string Policy = "Policy";
    public const string Claim = "Claim";
}
