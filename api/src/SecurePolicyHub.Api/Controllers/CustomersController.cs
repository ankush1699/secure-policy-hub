using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Policies;

namespace SecurePolicyHub.Api.Controllers;

public sealed record CustomerResponse(Guid Id, string Name);

public sealed record CustomerAssignmentResponse(Guid Id, string Name, string Email, Guid? AgentId, string? AgentName);

public sealed record AssignAgentRequest([Required] Guid? AgentId);

[ApiController]
[Route("api/v1/customers")]
public sealed class CustomersController(IPolicyService policies) : ControllerBase
{
    /// <summary>The calling agent's customers.</summary>
    [HttpGet]
    [Authorize(AccessPolicies.Agent)]
    [ProducesResponseType<IReadOnlyList<CustomerResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<IReadOnlyList<CustomerResponse>>> List(CancellationToken cancellationToken) =>
        (await policies.ListCustomersAsync(User.ToCaller(), cancellationToken))
            .Select(customer => new CustomerResponse(customer.Id, customer.Name)).ToList();
}

[ApiController]
[Route("api/v1/admin/customers")]
[Authorize(AccessPolicies.Admin)]
public sealed class AdminCustomersController(ICustomerAdministration customers) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResponse<CustomerAssignmentResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<PagedResponse<CustomerAssignmentResponse>>> List(
        [FromQuery] PageQuery query, CancellationToken cancellationToken)
    {
        var result = await customers.ListAsync(query.ToRequest(), cancellationToken);
        return new PagedResponse<CustomerAssignmentResponse>(
            [.. result.Items.Select(c => new CustomerAssignmentResponse(c.Id, c.Name, c.Email, c.AgentId, c.AgentName))],
            result.Page, result.PageSize, result.TotalCount);
    }

    /// <summary>Makes an agent responsible for a customer. The previous agent loses access at once.</summary>
    [HttpPut("{id:guid}/agent")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> AssignAgent(Guid id, AssignAgentRequest request, CancellationToken cancellationToken) =>
        await customers.AssignAgentAsync(id, request.AgentId!.Value, cancellationToken) ? NoContent() : NotFound();
}
