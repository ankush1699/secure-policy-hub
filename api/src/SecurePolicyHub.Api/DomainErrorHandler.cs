using Microsoft.AspNetCore.Diagnostics;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Api;

/// <summary>
/// A broken business rule becomes 422 and an edit conflict becomes 409, each with its message.
/// Everything else stays a generic 500.
/// </summary>
internal sealed class DomainErrorHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        (int Status, string Title)? answer = exception switch
        {
            RuleViolationException => (StatusCodes.Status422UnprocessableEntity, "This is not allowed."),
            ConflictException => (StatusCodes.Status409Conflict, "The record has changed."),
            _ => null,
        };
        if (answer is not { } known)
        {
            return false;
        }

        context.Response.StatusCode = known.Status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = known.Status, Title = known.Title, Detail = exception.Message },
        });
    }
}
