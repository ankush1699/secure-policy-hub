namespace SecurePolicyHub.Application.Reports;

/// <param name="AverageHoursToDecision">Null if none of the claims has been decided.</param>
public sealed record ClaimsSummaryRow(
    string PolicyType, int Claims, int Undecided, int Approved, int Rejected,
    decimal ClaimedAmount, decimal ApprovedAmount, decimal? AverageHoursToDecision);

public interface IClaimsReport
{
    /// <summary>Totals per policy type for claims submitted between the two days, both included.</summary>
    Task<IReadOnlyList<ClaimsSummaryRow>> SummarizeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
