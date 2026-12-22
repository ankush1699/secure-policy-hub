using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Api.Security;

/// <summary>The session must have proven a second factor. With a maximum age, it must have done so recently.</summary>
internal sealed record SecondFactor(TimeSpan? MaxAge) : IAuthorizationRequirement;

internal sealed class SecondFactorHandler(TimeProvider time) : AuthorizationHandler<SecondFactor>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SecondFactor requirement)
    {
        if (long.TryParse(context.User.FindFirstValue(TokenClaims.MfaAt), CultureInfo.InvariantCulture, out var seconds)
            && (requirement.MaxAge is not { } maxAge || time.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds) <= maxAge))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Tells the client that a code would help. A plain 403 means the role is wrong and nothing would.</summary>
internal sealed class SecondFactorAnswer(IProblemDetailsService problemDetails) : IAuthorizationMiddlewareResultHandler
{
    public const string Code = "mfa_required";
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden && result.AuthorizationFailure?.FailedRequirements.All(failed => failed is SecondFactor) == true)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails =
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Confirm with your second factor.",
                    Extensions = { ["code"] = Code },
                },
            });
            return;
        }

        await _default.HandleAsync(next, context, policy, result);
    }
}
