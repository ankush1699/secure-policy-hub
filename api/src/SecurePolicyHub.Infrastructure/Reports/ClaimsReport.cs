using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application.Reports;

namespace SecurePolicyHub.Infrastructure.Reports;

/// <summary>
/// Calls a routine inside the database. The values in the interpolated strings become parameters;
/// they are never pasted into the SQL.
/// </summary>
internal sealed class ClaimsReport(AppDbContext db) : IClaimsReport
{
    public async Task<IReadOnlyList<ClaimsSummaryRow>> SummarizeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var rows = db.Database.IsSqlServer()
            ? db.Database.SqlQuery<ClaimsSummaryRow>($"EXECUTE dbo.ClaimsSummary @From = {from}, @To = {to}")
            : db.Database.SqlQuery<ClaimsSummaryRow>($"SELECT * FROM claims_summary({from}, {to})");
        return await rows.ToListAsync(cancellationToken);
    }
}
