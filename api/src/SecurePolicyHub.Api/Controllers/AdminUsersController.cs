using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Api.Controllers;

public sealed record ChangeRoleRequest(
    [Required, AllowedValues(Roles.Customer, Roles.Agent, Roles.Adjuster, Roles.Admin)] string Role);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Values above the limits are refused, not silently reduced.</summary>
public sealed record PageQuery(
    [Range(1, 10_000)] int Page = 1,
    [Range(1, PageRequest.MaxPageSize)] int PageSize = 20)
{
    internal PageRequest ToRequest() => new(Page, PageSize);
}

[ApiController]
[Route("api/v1/admin/users")]
[Authorize(AccessPolicies.Admin)]
public sealed class AdminUsersController(IUserAdministration users) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResponse<UserResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<PagedResponse<UserResponse>>> List(
        [FromQuery] PageQuery query,
        [FromQuery, AllowedValues(null, Roles.Customer, Roles.Agent, Roles.Adjuster, Roles.Admin)] string? role,
        CancellationToken cancellationToken)
    {
        var result = await users.ListAsync(role, query.ToRequest(), cancellationToken);
        return new PagedResponse<UserResponse>(
            [.. result.Items.Select(UserResponse.From)], result.Page, result.PageSize, result.TotalCount);
    }

    /// <summary>Changes a user's role and signs them out everywhere.</summary>
    [HttpPut("{id:guid}/role")]
    [Authorize(AccessPolicies.AdminWithRecentMfa)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> ChangeRole(Guid id, ChangeRoleRequest request, CancellationToken cancellationToken) =>
        await users.ChangeRoleAsync(User.Id(), id, request.Role, cancellationToken) ? NoContent() : NotFound();
}
