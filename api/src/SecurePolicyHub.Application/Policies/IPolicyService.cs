using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.Application.Policies;

/// <summary>
/// Every method takes the caller and works only on what that caller may see. A policy of somebody
/// else gives null, exactly like one that does not exist.
/// </summary>
public interface IPolicyService
{
    Task<PagedResult<PolicyDetails>> ListAsync(
        Caller caller, PolicyFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<PolicyDetails?> FindAsync(Caller caller, Guid id, CancellationToken cancellationToken);

    /// <summary>Returns null if the customer is not assigned to the caller.</summary>
    Task<PolicyDetails?> CreateAsync(Caller caller, Guid customerId, PolicyTerms terms, CancellationToken cancellationToken);

    Task<PolicyDetails?> ChangeAsync(
        Caller caller, Guid id, int version, PolicyTerms terms, CancellationToken cancellationToken);

    Task<PolicyDetails?> ChangeStatusAsync(
        Caller caller, Guid id, int version, PolicyAction action, CancellationToken cancellationToken);

    /// <summary>The customers assigned to the calling agent.</summary>
    Task<IReadOnlyList<CustomerSummary>> ListCustomersAsync(Caller caller, CancellationToken cancellationToken);
}

public enum PolicyAction
{
    Quote,
    Activate,
    Cancel,
}

/// <summary>Sorting is an enum and not text, so no caller can bring their own column name.</summary>
public enum PolicySort
{
    CreatedAt,
    Number,
    Premium,
    StartDate,
    EndDate,
}

public sealed record PolicyFilter(PolicyStatus? Status, string? Search, PolicySort Sort, bool Descending);

public sealed record CustomerSummary(Guid Id, string Name);

/// <param name="OwnerUserId">For the authorization check. Not sent to the client.</param>
/// <param name="AgentUserId">For the authorization check. Not sent to the client.</param>
public sealed record PolicyDetails(
    Guid Id,
    string Number,
    CustomerSummary Customer,
    PolicyStatus Status,
    PolicyTerms Terms,
    decimal RemainingCoverage,
    int Version,
    Guid OwnerUserId,
    Guid? AgentUserId);
