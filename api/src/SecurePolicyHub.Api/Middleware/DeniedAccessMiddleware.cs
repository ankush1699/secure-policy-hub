using SecurePolicyHub.Application.Auditing;

namespace SecurePolicyHub.Api.Middleware;

/// <summary>
/// Writes an audit event whenever a signed-in caller is refused: 403 for the wrong role, 404 for a
/// record that does not exist or is not theirs. One place for all endpoints, so none can forget it.
/// </summary>
internal sealed class DeniedAccessMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        // Before the answer leaves, so nobody learns of a refusal that was not recorded.
        context.Response.OnStarting(() => RecordAsync(context));
        return next(context);
    }

    private static async Task RecordAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || context.GetEndpoint() is not RouteEndpoint endpoint
            || endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null
            || context.Response.StatusCode is not (StatusCodes.Status403Forbidden or StatusCodes.Status404NotFound))
        {
            return;
        }

        // The route pattern, not the address: an address could hold anything.
        var action = $"{context.Request.Method} {endpoint.RoutePattern.RawText}";
        var subject = (context.GetRouteValue("id") ?? context.GetRouteValue("policyId"))?.ToString();

        // Its own scope, because the request's database context may hold changes that were refused.
        await using var scope = context.RequestServices.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().RecordDeniedAsync(
            action, Guid.TryParse(subject, out var id) ? id : null, CancellationToken.None);
    }
}
