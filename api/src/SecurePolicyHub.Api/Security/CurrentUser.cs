using System.Security.Claims;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Api.Security;

internal static class CurrentUser
{
    /// <summary>The user ID from the validated token. Never take it from the request body or the URL.</summary>
    public static Guid Id(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(TokenClaims.UserId)!);
}
