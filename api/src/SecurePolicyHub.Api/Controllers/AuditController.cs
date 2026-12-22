using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Auditing;

namespace SecurePolicyHub.Api.Controllers;

public sealed record AuditQuery(
    AuditOutcome? Outcome,
    Guid? UserId,
    [Range(1, 10_000)] int Page = 1,
    [Range(1, PageRequest.MaxPageSize)] int PageSize = 20);

/// <summary>Read only. No endpoint changes or removes an audit event, and the database would refuse it.</summary>
[ApiController]
[Route("api/v1/admin/audit-events")]
[Authorize(AccessPolicies.Admin)]
public sealed class AuditController(IAuditLog auditLog) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResponse<AuditEntry>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<PagedResponse<AuditEntry>>> List(
        [FromQuery] AuditQuery query, CancellationToken cancellationToken)
    {
        var result = await auditLog.ListAsync(
            new AuditFilter(query.Outcome, query.UserId), new PageRequest(query.Page, query.PageSize), cancellationToken);
        return new PagedResponse<AuditEntry>(result.Items, result.Page, result.PageSize, result.TotalCount);
    }
}
