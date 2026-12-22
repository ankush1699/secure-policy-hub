using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;

namespace SecurePolicyHub.Api.Controllers;

public sealed record ClaimListQuery(
    ClaimStatus? Status,
    [Range(1, 10_000)] int Page = 1,
    [Range(1, PageRequest.MaxPageSize)] int PageSize = 20);

public sealed record SubmitClaimRequest(
    [Required] decimal? Amount,
    [Required] DateOnly? IncidentDate,
    [Required, StringLength(2000)] string Description);

public sealed record RejectClaimRequest([Required] int? Version, [Required, StringLength(500)] string Reason);

/// <summary>AdjusterName is null for customers, who do not need to know who decided.</summary>
public sealed record ClaimDecisionResponse(ClaimDecision Decision, string? AdjusterName, string? Reason, DateTimeOffset DecidedAt);

public sealed record ClaimDocumentResponse(Guid Id, string FileName, string ContentType, long Size, DateTimeOffset UploadedAt);

public sealed record ClaimResponse(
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
    IReadOnlyList<ClaimDecisionResponse> Decisions,
    IReadOnlyList<ClaimDocumentResponse> Documents,
    IReadOnlyList<ClaimAction> Actions)
{
    internal static ClaimResponse From(ClaimDetails claim, Caller caller) => new(
        claim.Id, claim.Number, claim.PolicyId, claim.PolicyNumber, claim.CustomerName, claim.Description,
        claim.IncidentDate, claim.Amount, claim.NeedsTwoApprovals, claim.Status, claim.SubmittedAt, claim.PaidAt, claim.Version,
        [.. claim.Decisions.Select(decision => new ClaimDecisionResponse(
            decision.Decision, caller.Role == Roles.Adjuster ? decision.AdjusterName : null, decision.Reason, decision.DecidedAt))],
        [.. claim.Documents.Select(document => new ClaimDocumentResponse(
            document.Id, document.FileName, document.ContentType, document.Size, document.UploadedAt))],
        [.. ActionsFor(claim, caller)]);

    /// <summary>Tells the screen which buttons make sense. The rules themselves are in the domain layer.</summary>
    private static IEnumerable<ClaimAction> ActionsFor(ClaimDetails claim, Caller caller)
    {
        if (caller.Role != Roles.Adjuster)
        {
            yield break;
        }

        var isReviewer = claim.AdjusterId == caller.UserId;
        var hasDecided = claim.Decisions.Any(decision => decision.AdjusterId == caller.UserId);
        switch (claim.Status)
        {
            case ClaimStatus.Submitted:
                yield return ClaimAction.Review;
                break;
            case ClaimStatus.UnderReview when !hasDecided && (isReviewer || claim.Decisions.Count > 0):
                yield return ClaimAction.Approve;
                yield return ClaimAction.Reject;
                break;
            case ClaimStatus.Approved when isReviewer:
                yield return ClaimAction.Pay;
                break;
        }
    }
}

[ApiController]
[Route("api/v1")]
public sealed class ClaimsController(IClaimService claims, IAuthorizationService authorization) : ControllerBase
{
    // The multipart envelope around the file needs a little room.
    private const int MaxUploadBytes = DocumentCheck.MaxBytes + (64 * 1024);

    /// <summary>Customers get their own claims, adjusters those they can work on.</summary>
    [HttpGet("claims")]
    [Authorize(AccessPolicies.CustomerOrAdjuster)]
    [ProducesResponseType<PagedResponse<ClaimResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<PagedResponse<ClaimResponse>>> List(
        [FromQuery] ClaimListQuery query, CancellationToken cancellationToken)
    {
        var caller = User.ToCaller();
        var result = await claims.ListAsync(caller, query.Status, new PageRequest(query.Page, query.PageSize), cancellationToken);
        return new PagedResponse<ClaimResponse>(
            [.. result.Items.Select(claim => ClaimResponse.From(claim, caller))], result.Page, result.PageSize, result.TotalCount);
    }

    [HttpGet("claims/{id:guid}")]
    [Authorize(AccessPolicies.CustomerOrAdjuster)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ClaimResponse>> Get(Guid id, CancellationToken cancellationToken) =>
        Answer(await FindAsync(id, ClaimAccess.View, cancellationToken));

    /// <summary>Files a claim. Sending it again with the same Idempotency-Key returns the first claim.</summary>
    [HttpPost("policies/{policyId:guid}/claims")]
    [Authorize(AccessPolicies.Customer)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<ClaimResponse>> Submit(
        Guid policyId,
        SubmitClaimRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required, RegularExpression("^[A-Za-z0-9-]{8,64}$")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var caller = User.ToCaller();
        var claim = await claims.SubmitAsync(caller, new NewClaim(
            policyId, request.Amount!.Value, request.IncidentDate!.Value, request.Description, idempotencyKey), cancellationToken);
        return claim is null
            ? NotFound()
            : CreatedAtAction(nameof(Get), new { id = claim.Id }, ClaimResponse.From(claim, caller));
    }

    /// <summary>Takes a new claim. From now on it belongs to the calling adjuster.</summary>
    [HttpPost("claims/{id:guid}/review")]
    [Authorize(AccessPolicies.Adjuster)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<ClaimResponse>> Review(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        DecideAsync(id, request.Version!.Value, ClaimAction.Review, null, cancellationToken);

    /// <summary>Approves a claim. Above 10,000 a second adjuster has to approve as well.</summary>
    [HttpPost("claims/{id:guid}/approve")]
    [Authorize(AccessPolicies.Adjuster)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<ClaimResponse>> Approve(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        DecideAsync(id, request.Version!.Value, ClaimAction.Approve, null, cancellationToken);

    [HttpPost("claims/{id:guid}/reject")]
    [Authorize(AccessPolicies.Adjuster)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<ClaimResponse>> Reject(Guid id, RejectClaimRequest request, CancellationToken cancellationToken) =>
        DecideAsync(id, request.Version!.Value, ClaimAction.Reject, request.Reason, cancellationToken);

    /// <summary>Records that an approved claim was paid. The payment itself happens outside this system.</summary>
    [HttpPost("claims/{id:guid}/pay")]
    [Authorize(AccessPolicies.Adjuster)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<ClaimResponse>> Pay(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        DecideAsync(id, request.Version!.Value, ClaimAction.Pay, null, cancellationToken);

    /// <summary>Adds a PDF, PNG or JPEG of up to 5 MB.</summary>
    [HttpPost("claims/{id:guid}/documents")]
    [Authorize(AccessPolicies.Customer)]
    [RequestSizeLimit(MaxUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    [ProducesResponseType<ClaimResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<ClaimResponse>> AddDocument(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        if (await FindAsync(id, ClaimAccess.Contribute, cancellationToken) is null)
        {
            return NotFound();
        }

        if (file.Length > DocumentCheck.MaxBytes)
        {
            throw new RuleViolationException("A document can be at most 5 MB.");
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);
        var document = DocumentCheck.Check(file.FileName, content.ToArray());
        return Answer(await claims.AddDocumentAsync(User.ToCaller(), id, document, cancellationToken));
    }

    [HttpGet("claims/{id:guid}/documents/{documentId:guid}")]
    [Authorize(AccessPolicies.CustomerOrAdjuster)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "application/octet-stream")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetDocument(Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var claim = await FindAsync(id, ClaimAccess.View, cancellationToken);
        var document = claim?.Documents.SingleOrDefault(d => d.Id == documentId);
        return document is not null
            && await claims.OpenDocumentAsync(User.ToCaller(), id, documentId, cancellationToken) is { } content
                // Naming the file makes it a download, so a browser never displays it as a page.
                ? File(content, document.ContentType, document.FileName)
                : NotFound();
    }

    private async Task<ActionResult<ClaimResponse>> DecideAsync(
        Guid id, int version, ClaimAction action, string? reason, CancellationToken cancellationToken) =>
        await FindAsync(id, ClaimAccess.Decide, cancellationToken) is null
            ? NotFound()
            : Answer(await claims.DecideAsync(User.ToCaller(), id, version, action, reason, cancellationToken));

    private ActionResult<ClaimResponse> Answer(ClaimDetails? claim) =>
        claim is null ? NotFound() : ClaimResponse.From(claim, User.ToCaller());

    private async Task<ClaimDetails?> FindAsync(Guid id, ClaimAccess access, CancellationToken cancellationToken) =>
        await claims.FindAsync(User.ToCaller(), id, cancellationToken) is { } claim
            && (await authorization.AuthorizeAsync(User, claim, access)).Succeeded
                ? claim
                : null;
}
