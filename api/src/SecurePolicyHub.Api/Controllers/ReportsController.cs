using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Reports;

namespace SecurePolicyHub.Api.Controllers;

public sealed record ReportQuery([Required] DateOnly? From, [Required] DateOnly? To) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (To < From)
        {
            yield return new ValidationResult("The end must not be before the start.", [nameof(To)]);
        }
    }
}

[ApiController]
[Route("api/v1/reports")]
[Authorize(AccessPolicies.Admin)]
public sealed class ReportsController(IClaimsReport report) : ControllerBase
{
    /// <summary>Totals per policy type. Administrators see sums, not single claims.</summary>
    [HttpGet("claims-summary")]
    [ProducesResponseType<IReadOnlyList<ClaimsSummaryRow>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<ClaimsSummaryRow>>> ClaimsSummary(
        [FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
        Ok(await report.SummarizeAsync(query.From!.Value, query.To!.Value, cancellationToken));
}
