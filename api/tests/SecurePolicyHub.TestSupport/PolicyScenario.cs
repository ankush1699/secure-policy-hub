using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure;

namespace SecurePolicyHub.TestSupport;

/// <summary>A signed-in agent with one signed-in customer.</summary>
public sealed record PolicyScenario(HttpClient Agent, HttpClient Customer, TestUser AgentUser, TestUser CustomerUser, Guid CustomerId)
{
    public static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    public static async Task<PolicyScenario> CreateAsync(ApiFactory api, string? customerName = null)
    {
        var agent = await api.CreateUserAsync(Roles.Agent);
        var customer = await api.CreateUserAsync(Roles.Customer, customerName);

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = await db.Customers.SingleAsync(c => c.UserId == customer.Id);
        record.AssignTo(agent.Id);
        await db.SaveChangesAsync();

        return new PolicyScenario(await api.SignInAsync(agent), await api.SignInAsync(customer), agent, customer, record.Id);
    }

    public CreatePolicyRequest NewPolicy(decimal premium = 500m, decimal coverage = 10_000m) =>
        new(CustomerId, PolicyType.Home, premium, coverage, Today, Today.AddYears(1));

    /// <summary>Creates a policy and moves it forward to the given status.</summary>
    public async Task<PolicyResponse> PolicyAsync(
        PolicyStatus status = PolicyStatus.Active, decimal premium = 500m, decimal coverage = 10_000m)
    {
        var policy = await Agent.PostJsonAsync("/api/v1/policies", NewPolicy(premium, coverage)).ReadAsync<PolicyResponse>();
        foreach (var (step, reached) in new[]
        {
            ("quote", PolicyStatus.Quoted), ("activate", PolicyStatus.Active), ("cancel", PolicyStatus.Cancelled),
        })
        {
            if (policy.Status == status)
            {
                break;
            }

            policy = await Agent.PostJsonAsync($"/api/v1/policies/{policy.Id}/{step}", new VersionRequest(policy.Version))
                .ReadAsync<PolicyResponse>();
            if (policy.Status != reached)
            {
                throw new InvalidOperationException($"Expected {reached}, got {policy.Status}.");
            }
        }

        return policy;
    }
}
