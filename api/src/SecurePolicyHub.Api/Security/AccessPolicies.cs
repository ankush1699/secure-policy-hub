using Microsoft.AspNetCore.Authorization;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Api.Security;

/// <summary>Named authorization policies. An endpoint without one of them, or [AllowAnonymous], refuses everybody.</summary>
internal static class AccessPolicies
{
    public const string SignedIn = nameof(SignedIn);
    public const string Agent = nameof(Agent);
    public const string CustomerOrAgent = nameof(CustomerOrAgent);
    public const string Admin = nameof(Admin);

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(SignedIn, policy => policy.RequireRole(Roles.All));
        options.AddPolicy(Agent, policy => policy.RequireRole(Roles.Agent));
        options.AddPolicy(CustomerOrAgent, policy => policy.RequireRole(Roles.Customer, Roles.Agent));
        options.AddPolicy(Admin, policy => policy.RequireRole(Roles.Admin));

        // Forgetting to choose a policy closes the endpoint instead of opening it.
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(_ => false)
            .Build();
        options.DefaultPolicy = options.FallbackPolicy;
    }
}
