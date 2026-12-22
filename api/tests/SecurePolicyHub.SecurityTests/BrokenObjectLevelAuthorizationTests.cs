using System.Net;
using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API1:2023, broken object level authorization (BOLA, also called IDOR).</summary>
public class BrokenObjectLevelAuthorizationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_customer_cannot_find_out_that_someone_elses_policy_exists()
    {
        var attacker = await PolicyScenario.CreateAsync(api);
        var victim = await PolicyScenario.CreateAsync(api, "Vera Victim");
        var policy = await victim.PolicyAsync();

        var foreign = await attacker.Customer.GetAsync($"/api/v1/policies/{policy.Id}");
        var missing = await attacker.Customer.GetAsync($"/api/v1/policies/{Guid.NewGuid()}");
        var search = await attacker.Customer.GetAsync<PagedResponse<PolicyResponse>>($"/api/v1/policies?search={policy.Number}");

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(0, search.TotalCount);
    }

    [Fact]
    public async Task An_agent_cannot_touch_the_policies_of_another_agents_customer()
    {
        var attacker = await PolicyScenario.CreateAsync(api);
        var victim = await PolicyScenario.CreateAsync(api);
        var policy = await victim.PolicyAsync(PolicyStatus.Draft);
        var path = $"/api/v1/policies/{policy.Id}";
        var terms = victim.NewPolicy(1m);
        var version = new VersionRequest(policy.Version);

        HttpResponseMessage[] attempts =
        [
            await attacker.Agent.GetAsync(path),
            await attacker.Agent.PutJsonAsync(path, new ChangePolicyRequest(
                policy.Version, terms.Type, terms.Premium, terms.CoverageLimit, terms.StartDate, terms.EndDate)),
            await attacker.Agent.PostJsonAsync($"{path}/quote", version),
            await attacker.Agent.PostJsonAsync($"{path}/activate", version),
            await attacker.Agent.PostJsonAsync($"{path}/cancel", version),
            await attacker.Agent.PostJsonAsync("/api/v1/policies", terms),
        ];
        var after = await victim.Agent.GetAsync<PolicyResponse>(path);

        Assert.All(attempts, attempt => Assert.Equal(HttpStatusCode.NotFound, attempt.StatusCode));
        Assert.Equal(policy, after);
    }

    [Fact]
    public async Task The_previous_agent_loses_access_when_a_customer_is_reassigned()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var newAgent = await api.CreateUserAsync(Roles.Agent);

        await admin.PutJsonAsync($"/api/v1/admin/customers/{scenario.CustomerId}/agent", new AssignAgentRequest(newAgent.Id));

        Assert.Equal(HttpStatusCode.NotFound, (await scenario.Agent.GetAsync($"/api/v1/policies/{policy.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await api.SignInAsync(newAgent)).GetAsync($"/api/v1/policies/{policy.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_customer_who_became_an_agent_cannot_manage_their_own_policies()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync(PolicyStatus.Quoted);
        var admin = await api.SignInAsNewAsync(Roles.Admin);

        await admin.PutJsonAsync($"/api/v1/admin/users/{scenario.CustomerUser.Id}/role", new ChangeRoleRequest(Roles.Agent));
        var assigned = await admin.PutJsonAsync(
            $"/api/v1/admin/customers/{scenario.CustomerId}/agent", new AssignAgentRequest(scenario.CustomerUser.Id));
        var promoted = await api.SignInAsync(scenario.CustomerUser);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, assigned.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await promoted.GetAsync($"/api/v1/policies/{policy.Id}")).StatusCode);
    }
}
