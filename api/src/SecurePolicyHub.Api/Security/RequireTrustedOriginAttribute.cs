using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SecurePolicyHub.Api.Security;

/// <summary>
/// For the endpoints that read the refresh cookie. A browser attaches cookies by itself and always
/// sends the Origin of the calling page, so a request from another site is recognised and refused.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireTrustedOriginAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var trusted = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>().AllowedOrigins();
        if (!trusted.Contains(context.HttpContext.Request.Headers.Origin.ToString(), StringComparer.OrdinalIgnoreCase))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}

internal static class OriginConfiguration
{
    /// <summary>The web app's own addresses. Used for CORS and for the cookie endpoints.</summary>
    public static string[] AllowedOrigins(this IConfiguration configuration) =>
        [.. (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? []).Where(origin => origin.Length > 0)];
}
