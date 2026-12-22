using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Auth;

namespace SecurePolicyHub.Api.Controllers;

public sealed record MfaSetupRequest([Required, StringLength(128)] string Password);

public sealed record MfaCodeRequest([Required, StringLength(30)] string Code);

/// <summary>Shown once. The server keeps only hashes.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>
/// Manages the caller's own second factor. After enable, confirm and disable, the client calls
/// refresh to get an access token that reflects the change.
/// </summary>
[ApiController]
[Route("api/v1/auth/mfa")]
[Authorize(AccessPolicies.SignedIn)]
[EnableRateLimiting(RateLimits.Credentials)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
public sealed class MfaController(IMfaService mfa) : ControllerBase
{
    [HttpPost("setup")]
    [ProducesResponseType<MfaSetup>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<MfaSetup>> Setup(MfaSetupRequest request, CancellationToken cancellationToken) =>
        await mfa.BeginSetupAsync(User.Id(), request.Password, cancellationToken);

    [HttpPost("enable")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<RecoveryCodesResponse>> Enable(MfaCodeRequest request, CancellationToken cancellationToken) =>
        new RecoveryCodesResponse(await mfa.EnableAsync(User.Id(), User.SessionId(), request.Code, cancellationToken));

    [HttpPost("confirm")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Confirm(MfaCodeRequest request, CancellationToken cancellationToken)
    {
        await mfa.ConfirmAsync(User.Id(), User.SessionId(), request.Code, cancellationToken);
        return NoContent();
    }

    [HttpPost("recovery-codes")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<RecoveryCodesResponse>> ReplaceRecoveryCodes(
        MfaCodeRequest request, CancellationToken cancellationToken) =>
        new RecoveryCodesResponse(await mfa.ReplaceRecoveryCodesAsync(User.Id(), request.Code, cancellationToken));

    [HttpPost("disable")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Disable(MfaCodeRequest request, CancellationToken cancellationToken)
    {
        await mfa.DisableAsync(User.Id(), request.Code, cancellationToken);
        return NoContent();
    }
}
