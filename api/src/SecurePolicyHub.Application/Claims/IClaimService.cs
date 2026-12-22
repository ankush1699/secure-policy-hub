using SecurePolicyHub.Domain.Claims;

namespace SecurePolicyHub.Application.Claims;

/// <summary>As with policies, a claim the caller may not see gives null, like one that does not exist.</summary>
public interface IClaimService
{
    Task<PagedResult<ClaimDetails>> ListAsync(
        Caller caller, ClaimStatus? status, PageRequest page, CancellationToken cancellationToken);

    Task<ClaimDetails?> FindAsync(Caller caller, Guid id, CancellationToken cancellationToken);

    /// <summary>Repeating a call with the same key returns the claim created the first time.</summary>
    Task<ClaimDetails?> SubmitAsync(Caller caller, NewClaim claim, CancellationToken cancellationToken);

    Task<ClaimDetails?> DecideAsync(
        Caller caller, Guid id, int version, ClaimAction action, string? reason, CancellationToken cancellationToken);

    /// <summary>The content must already have passed <see cref="DocumentCheck"/>.</summary>
    Task<ClaimDetails?> AddDocumentAsync(Caller caller, Guid id, CheckedDocument document, CancellationToken cancellationToken);

    Task<Stream?> OpenDocumentAsync(Caller caller, Guid id, Guid documentId, CancellationToken cancellationToken);
}

public enum ClaimAction
{
    Review,
    Approve,
    Reject,
    Pay,
}

public sealed record NewClaim(Guid PolicyId, decimal Amount, DateOnly IncidentDate, string Description, string IdempotencyKey);

public sealed record ClaimDecisionDetails(ClaimDecision Decision, Guid AdjusterId, string AdjusterName, string? Reason, DateTimeOffset DecidedAt);

public sealed record ClaimDocumentDetails(Guid Id, string FileName, string ContentType, long Size, DateTimeOffset UploadedAt);

/// <param name="OwnerUserId">For the authorization check. Not sent to the client.</param>
public sealed record ClaimDetails(
    Guid Id,
    string Number,
    Guid PolicyId,
    string PolicyNumber,
    string CustomerName,
    string Description,
    DateOnly IncidentDate,
    decimal Amount,
    bool NeedsTwoApprovals,
    ClaimStatus Status,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? PaidAt,
    int Version,
    IReadOnlyList<ClaimDecisionDetails> Decisions,
    IReadOnlyList<ClaimDocumentDetails> Documents,
    Guid OwnerUserId,
    Guid? AdjusterId);
