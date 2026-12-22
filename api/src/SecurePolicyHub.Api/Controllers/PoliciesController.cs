using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.Api.Controllers;

public sealed record PolicyListQuery(
    PolicyStatus? Status,
    [StringLength(50)] string? Search,
    PolicySort Sort = PolicySort.CreatedAt,
    bool Descending = true,
    [Range(1, 10_000)] int Page = 1,
    [Range(1, PageRequest.MaxPageSize)] int PageSize = 20);

/// <summary>There is no owner, status or number here. The server decides those.</summary>
public sealed record CreatePolicyRequest(
    [Required] Guid? CustomerId,
    [Required] PolicyType? Type,
    [Required] decimal? Premium,
    [Required] decimal? CoverageLimit,
    [Required] DateOnly? StartDate,
    [Required] DateOnly? EndDate)
{
    internal PolicyTerms Terms => new(Type!.Value, Premium!.Value, CoverageLimit!.Value, StartDate!.Value, EndDate!.Value);
}

public sealed record ChangePolicyRequest(
    [Required] int? Version,
    [Required] PolicyType? Type,
    [Required] decimal? Premium,
    [Required] decimal? CoverageLimit,
    [Required] DateOnly? StartDate,
    [Required] DateOnly? EndDate)
{
    internal PolicyTerms Terms => new(Type!.Value, Premium!.Value, CoverageLimit!.Value, StartDate!.Value, EndDate!.Value);
}

/// <summary>The version the caller saw. A different one in the database means someone else was faster.</summary>
public sealed record VersionRequest([Required] int? Version);

public sealed record PolicyResponse(
    Guid Id,
    string Number,
    Guid CustomerId,
    string CustomerName,
    PolicyType Type,
    PolicyStatus Status,
    decimal Premium,
    decimal CoverageLimit,
    decimal RemainingCoverage,
    DateOnly StartDate,
    DateOnly EndDate,
    int Version)
{
    internal static PolicyResponse From(PolicyDetails policy) => new(
        policy.Id, policy.Number, policy.Customer.Id, policy.Customer.Name, policy.Terms.Type, policy.Status,
        policy.Terms.Premium, policy.Terms.CoverageLimit, policy.RemainingCoverage,
        policy.Terms.StartDate, policy.Terms.EndDate, policy.Version);
}

[ApiController]
[Route("api/v1/policies")]
public sealed class PoliciesController(IPolicyService policies, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>Customers get their own policies, agents those of their customers.</summary>
    [HttpGet]
    [Authorize(AccessPolicies.CustomerOrAgent)]
    [ProducesResponseType<PagedResponse<PolicyResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<PagedResponse<PolicyResponse>>> List(
        [FromQuery] PolicyListQuery query, CancellationToken cancellationToken)
    {
        var result = await policies.ListAsync(
            User.ToCaller(),
            new PolicyFilter(query.Status, query.Search, query.Sort, query.Descending),
            new PageRequest(query.Page, query.PageSize),
            cancellationToken);
        return new PagedResponse<PolicyResponse>(
            [.. result.Items.Select(PolicyResponse.From)], result.Page, result.PageSize, result.TotalCount);
    }

    [HttpGet("{id:guid}")]
    [Authorize(AccessPolicies.CustomerOrAgent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<PolicyResponse>> Get(Guid id, CancellationToken cancellationToken) =>
        await FindAsync(id, PolicyAccess.View, cancellationToken) is { } policy ? PolicyResponse.From(policy) : NotFound();

    /// <summary>Creates a draft for one of the agent's customers.</summary>
    [HttpPost]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<PolicyResponse>> Create(CreatePolicyRequest request, CancellationToken cancellationToken) =>
        await policies.CreateAsync(User.ToCaller(), request.CustomerId!.Value, request.Terms, cancellationToken) is { } policy
            ? CreatedAtAction(nameof(Get), new { id = policy.Id }, PolicyResponse.From(policy))
            : NotFound();

    /// <summary>Changes a draft.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<PolicyResponse>> Change(
        Guid id, ChangePolicyRequest request, CancellationToken cancellationToken) =>
        ManageAsync(id, () => policies.ChangeAsync(
            User.ToCaller(), id, request.Version!.Value, request.Terms, cancellationToken), cancellationToken);

    /// <summary>Offers a draft to the customer, who can see it from now on.</summary>
    [HttpPost("{id:guid}/quote")]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<PolicyResponse>> Quote(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, request, PolicyAction.Quote, cancellationToken);

    [HttpPost("{id:guid}/activate")]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<PolicyResponse>> Activate(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, request, PolicyAction.Activate, cancellationToken);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<PolicyResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public Task<ActionResult<PolicyResponse>> Cancel(Guid id, VersionRequest request, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, request, PolicyAction.Cancel, cancellationToken);

    private Task<ActionResult<PolicyResponse>> ChangeStatusAsync(
        Guid id, VersionRequest request, PolicyAction action, CancellationToken cancellationToken) =>
        ManageAsync(id, () => policies.ChangeStatusAsync(
            User.ToCaller(), id, request.Version!.Value, action, cancellationToken), cancellationToken);

    private async Task<ActionResult<PolicyResponse>> ManageAsync(
        Guid id, Func<Task<PolicyDetails?>> change, CancellationToken cancellationToken) =>
        await FindAsync(id, PolicyAccess.Manage, cancellationToken) is not null && await change() is { } changed
            ? PolicyResponse.From(changed)
            : NotFound();

    // "Not yours" and "does not exist" give the same answer, so an ID cannot be tested for existence.
    private async Task<PolicyDetails?> FindAsync(Guid id, PolicyAccess access, CancellationToken cancellationToken) =>
        await policies.FindAsync(User.ToCaller(), id, cancellationToken) is { } policy
            && (await authorization.AuthorizeAsync(User, policy, access)).Succeeded
                ? policy
                : null;
}
