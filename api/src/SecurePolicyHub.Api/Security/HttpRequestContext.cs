using SecurePolicyHub.Application;

namespace SecurePolicyHub.Api.Security;

internal sealed class HttpRequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public Caller? Caller => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user.ToCaller() : null;

    public string? CorrelationId => accessor.HttpContext?.TraceIdentifier;
}
