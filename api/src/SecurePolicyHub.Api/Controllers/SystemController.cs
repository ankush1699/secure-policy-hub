using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecurePolicyHub.Application;

namespace SecurePolicyHub.Api.Controllers;

public sealed record SystemStatusResponse(bool ApiAvailable, bool DatabaseAvailable, DateTimeOffset CheckedAt);

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(IDatabaseProbe probe) : ControllerBase
{
    /// <summary>Tells the web app whether the API and its database are available.</summary>
    [HttpGet("status")]
    [AllowAnonymous]
    [ProducesResponseType<SystemStatusResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<SystemStatusResponse>> GetStatus(CancellationToken cancellationToken) =>
        new SystemStatusResponse(true, await probe.CanConnectAsync(cancellationToken), DateTimeOffset.UtcNow);
}
