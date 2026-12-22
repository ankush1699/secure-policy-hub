using static SecurePolicyHub.Domain.Rules;

namespace SecurePolicyHub.Domain.Claims;

public enum ClaimStatus
{
    Submitted,
    UnderReview,
    Approved,
    Rejected,
    Paid,
}

public enum ClaimDecision
{
    Approved,
    Rejected,
}

/// <summary>One adjuster's decision. A claim above the limit needs two approvals from different people.</summary>
public sealed class ClaimApproval
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid ClaimId { get; private init; }
    public Guid AdjusterId { get; private init; }
    public ClaimDecision Decision { get; private init; }
    public string? Reason { get; private init; }
    public DateTimeOffset DecidedAt { get; private init; }

    internal static ClaimApproval Of(Claim claim, Guid adjusterId, ClaimDecision decision, string? reason, DateTimeOffset now) =>
        new() { ClaimId = claim.Id, AdjusterId = adjusterId, Decision = decision, Reason = reason, DecidedAt = now };
}

/// <summary>Describes an uploaded file. The file itself is in the document store under StorageName.</summary>
public sealed class ClaimDocument
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid ClaimId { get; private init; }
    public string FileName { get; private init; } = "";
    public string ContentType { get; private init; } = "";
    public long Size { get; private init; }
    public string StorageName { get; private init; } = "";
    public DateTimeOffset UploadedAt { get; private init; }

    internal static ClaimDocument Of(
        Claim claim, string fileName, string contentType, long size, string storageName, DateTimeOffset now) => new()
    {
        ClaimId = claim.Id, FileName = fileName, ContentType = contentType, Size = size, StorageName = storageName, UploadedAt = now,
    };
}

/// <summary>Submitted → UnderReview → Approved or Rejected; Approved → Paid.</summary>
public sealed class Claim
{
    /// <summary>One adjuster may approve up to this amount alone.</summary>
    public const decimal SingleApprovalLimit = 10_000m;

    public const int MaxDocuments = 10;

    private readonly List<ClaimApproval> _approvals = [];
    private readonly List<ClaimDocument> _documents = [];

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public string Number { get; private init; } = "";
    public Guid PolicyId { get; private init; }
    public Guid CustomerId { get; private init; }
    public string Description { get; private init; } = "";
    public DateOnly IncidentDate { get; private init; }
    public decimal Amount { get; private init; }
    public ClaimStatus Status { get; private set; } = ClaimStatus.Submitted;
    public Guid? AdjusterId { get; private set; }
    public DateTimeOffset SubmittedAt { get; private init; }
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>Chosen by the client and unique per customer, so sending a claim twice creates it once.</summary>
    public string IdempotencyKey { get; private init; } = "";

    /// <summary>Fingerprint of the original request. The same key with other content is a mistake.</summary>
    public byte[] RequestHash { get; private init; } = [];

    public int Version { get; private set; } = 1;

    public IReadOnlyList<ClaimApproval> Approvals => _approvals;
    public IReadOnlyList<ClaimDocument> Documents => _documents;

    public bool NeedsTwoApprovals => Amount > SingleApprovalLimit;

    public static Claim Submit(
        string number,
        Guid policyId,
        Guid customerId,
        decimal amount,
        DateOnly incidentDate,
        string description,
        string idempotencyKey,
        byte[] requestHash,
        DateTimeOffset now)
    {
        Require(amount > 0 && HasCents(amount), "The amount must be above 0 with at most two decimals.");
        Require(incidentDate <= DateOnly.FromDateTime(now.UtcDateTime), "The incident date cannot be in the future.");

        return new Claim
        {
            Number = number,
            PolicyId = policyId,
            CustomerId = customerId,
            Amount = amount,
            IncidentDate = incidentDate,
            Description = description.Trim(),
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            SubmittedAt = now,
        };
    }

    public void StartReview(Guid adjusterId)
    {
        Require(Status == ClaimStatus.Submitted, "Someone is already reviewing this claim.");
        AdjusterId = adjusterId;
        MoveTo(ClaimStatus.UnderReview);
    }

    public void Approve(Guid adjusterId, DateTimeOffset now)
    {
        RequireMayDecide(adjusterId);
        _approvals.Add(ClaimApproval.Of(this, adjusterId, ClaimDecision.Approved, null, now));
        MoveTo(NeedsTwoApprovals && _approvals.Count < 2 ? ClaimStatus.UnderReview : ClaimStatus.Approved);
    }

    public void Reject(Guid adjusterId, string reason, DateTimeOffset now)
    {
        RequireMayDecide(adjusterId);
        Require(!string.IsNullOrWhiteSpace(reason), "A rejection needs a reason.");
        _approvals.Add(ClaimApproval.Of(this, adjusterId, ClaimDecision.Rejected, reason.Trim(), now));
        MoveTo(ClaimStatus.Rejected);
    }

    public void MarkPaid(Guid adjusterId, DateTimeOffset now)
    {
        Require(Status == ClaimStatus.Approved, "Only an approved claim can be paid.");
        Require(adjusterId == AdjusterId, "Only the adjuster who reviewed this claim can mark it as paid.");
        PaidAt = now;
        MoveTo(ClaimStatus.Paid);
    }

    public ClaimDocument AddDocument(string fileName, string contentType, long size, string storageName, DateTimeOffset now)
    {
        Require(Status is ClaimStatus.Submitted or ClaimStatus.UnderReview, "This claim is closed, so documents cannot be added.");
        Require(_documents.Count < MaxDocuments, $"A claim can have at most {MaxDocuments} documents.");
        var document = ClaimDocument.Of(this, fileName, contentType, size, storageName, now);
        _documents.Add(document);
        Version++;
        return document;
    }

    private void RequireMayDecide(Guid adjusterId)
    {
        Require(Status == ClaimStatus.UnderReview, "This claim is not under review.");
        Require(_approvals.All(approval => approval.AdjusterId != adjusterId),
            "You have already approved this claim. The second approval must come from someone else.");
        Require(_approvals.Count > 0 || adjusterId == AdjusterId, "Only the adjuster who is reviewing this claim can decide first.");
    }

    private void MoveTo(ClaimStatus status)
    {
        Status = status;
        Version++;
    }
}
