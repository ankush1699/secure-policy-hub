namespace SecurePolicyHub.Application.Admin;

public interface ICustomerAdministration
{
    Task<PagedResult<CustomerAssignment>> ListAsync(PageRequest page, CancellationToken cancellationToken);

    /// <summary>Returns false if there is no such customer.</summary>
    Task<bool> AssignAgentAsync(Guid customerId, Guid agentId, CancellationToken cancellationToken);
}

public sealed record CustomerAssignment(Guid Id, string Name, string Email, Guid? AgentId, string? AgentName);
