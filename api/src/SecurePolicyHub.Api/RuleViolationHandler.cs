using Microsoft.AspNetCore.Diagnostics;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Api;

/// <summary>Turns a broken business rule into a 422 with its message. Everything else stays a generic 500.</summary>
internal sealed class RuleViolationHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not RuleViolationException violation)
        {
            return false;
        }

        context.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = context.Response.StatusCode, Title = "This is not allowed.", Detail = violation.Message },
        });
    }
}
