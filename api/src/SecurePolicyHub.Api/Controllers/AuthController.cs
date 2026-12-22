using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Auth;

namespace SecurePolicyHub.Api.Controllers;

public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    [Required, StringLength(100)] string FullName);

public sealed record SignInRequest(
    [Required, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record UserResponse(Guid Id, string Email, string FullName, string Role)
{
    internal static UserResponse From(UserProfile user) => new(user.Id, user.Email, user.FullName, user.Role);
}

/// <summary>The refresh token is not here: it travels only in the cookie.</summary>
public sealed record SessionResponse(string AccessToken, DateTimeOffset ExpiresAt, UserResponse User);

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>Creates a customer account.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Credentials)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.RegisterAsync(request.Email, request.Password, request.FullName, cancellationToken);
        if (result.Succeeded)
        {
            return NoContent();
        }

        foreach (var (field, messages) in result.Errors)
        {
            foreach (var message in messages)
            {
                ModelState.AddModelError(field, message);
            }
        }

        return ValidationProblem();
    }

    /// <summary>Starts a session. Every failure gets the same answer.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Credentials)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<ActionResult<SessionResponse>> SignIn(SignInRequest request, CancellationToken cancellationToken) =>
        await auth.SignInAsync(request.Email, request.Password, cancellationToken) is { } tokens
            ? Session(tokens)
            : Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "The email or password is wrong, or the account is locked for a few minutes.");

    /// <summary>Exchanges the refresh cookie for a new access token and a new cookie.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [RequireTrustedOrigin]
    [EnableRateLimiting(RateLimits.Session)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<ActionResult<SessionResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (RefreshCookie.Read(Request) is { } token && await auth.RefreshAsync(token, cancellationToken) is { } tokens)
        {
            return Session(tokens);
        }

        RefreshCookie.Delete(Response);
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in again.");
    }

    /// <summary>Ends the session on the server and removes the cookie.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [RequireTrustedOrigin]
    [EnableRateLimiting(RateLimits.Session)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SignOut(CancellationToken cancellationToken)
    {
        if (RefreshCookie.Read(Request) is { } token)
        {
            await auth.SignOutAsync(token, cancellationToken);
        }

        RefreshCookie.Delete(Response);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize(AccessPolicies.SignedIn)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<UserResponse>> GetMe(CancellationToken cancellationToken) =>
        await auth.FindProfileAsync(User.Id(), cancellationToken) is { } user ? UserResponse.From(user) : Unauthorized();

    private SessionResponse Session(SessionTokens tokens)
    {
        RefreshCookie.Write(Response, tokens.RefreshToken, tokens.RefreshTokenExpiresAt);
        return new SessionResponse(tokens.AccessToken, tokens.AccessTokenExpiresAt, UserResponse.From(tokens.User));
    }
}
