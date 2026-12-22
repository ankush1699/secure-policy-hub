using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

public class PolicyEndpointTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task An_agent_takes_a_policy_from_draft_to_cancelled()
    {
        var scenario = await PolicyScenario.CreateAsync(api, "Cora Customer");

        var response = await scenario.Agent.PostJsonAsync("/api/v1/policies", scenario.NewPolicy(499.99m));
        var draft = await Task.FromResult(response).ReadAsync<PolicyResponse>();
        var cancelled = await scenario.PolicyAsync(PolicyStatus.Cancelled);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.EndsWith($"/api/v1/policies/{draft.Id}", response.Headers.Location!.ToString());
        Assert.Equal((PolicyStatus.Draft, 499.99m, "Cora Customer", 1), (draft.Status, draft.Premium, draft.CustomerName, draft.Version));
        Assert.Equal((PolicyStatus.Cancelled, 4), (cancelled.Status, cancelled.Version));
    }

    [Fact]
    public async Task A_customer_sees_a_policy_once_it_is_quoted()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var draft = await scenario.PolicyAsync(PolicyStatus.Draft);
        var quoted = await scenario.PolicyAsync(PolicyStatus.Quoted);

        var visible = await scenario.Customer.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies");

        Assert.Equal([quoted.Id], visible.Items.Select(policy => policy.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.Customer.GetAsync($"/api/v1/policies/{draft.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_list_filters_sorts_and_pages()
    {
        var scenario = await PolicyScenario.CreateAsync(api, "Percy 100% Sign");
        foreach (var premium in new[] { 30m, 10m, 20m })
        {
            await scenario.PolicyAsync(PolicyStatus.Active, premium);
        }

        await scenario.PolicyAsync(PolicyStatus.Draft, 5m);

        async Task<decimal[]> PremiumsAsync(string query) =>
            [.. (await scenario.Agent.GetAsync<PagedResponse<PolicyResponse>>($"/api/v1/policies?{query}")).Items.Select(p => p.Premium)];

        Assert.Equal([10m, 20m, 30m], await PremiumsAsync("status=Active&sort=Premium&descending=false"));
        Assert.Equal([30m, 20m], await PremiumsAsync("sort=Premium&pageSize=2"));
        Assert.Equal([10m, 5m], await PremiumsAsync("sort=Premium&pageSize=2&page=2"));
        Assert.Equal(4, (await PremiumsAsync("search=PERCY")).Length);
        Assert.Equal(4, (await PremiumsAsync("search=100%25")).Length);
        Assert.Empty(await PremiumsAsync("search=p%25y"));
    }

    [Fact]
    public async Task A_policy_past_its_end_date_is_expired_in_the_list_and_in_the_filter()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        await api.Database.SqlAsync(api.Database.Owner,
            """UPDATE "Policies" SET "StartDate" = '2020-01-01', "EndDate" = '2021-01-01' WHERE "Id" = @p1""", policy.Id);

        var expired = await scenario.Customer.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies?status=Expired");
        var active = await scenario.Customer.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies?status=Active");

        Assert.Equal(PolicyStatus.Expired, Assert.Single(expired.Items).Status);
        Assert.Empty(active.Items);
    }

    [Fact]
    public async Task Broken_rules_are_explained()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var draft = await scenario.PolicyAsync(PolicyStatus.Draft);

        var skipped = await scenario.Agent.PostJsonAsync($"/api/v1/policies/{draft.Id}/activate", new VersionRequest(draft.Version));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, skipped.StatusCode);
        Assert.Contains("Only a quoted policy can be activated.", await skipped.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_edit_based_on_an_old_version_is_refused()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var draft = await scenario.PolicyAsync(PolicyStatus.Draft);
        var terms = scenario.NewPolicy(700m);
        var change = new ChangePolicyRequest(
            draft.Version, terms.Type, terms.Premium, terms.CoverageLimit, terms.StartDate, terms.EndDate);

        var first = await scenario.Agent.PutJsonAsync($"/api/v1/policies/{draft.Id}", change);
        var second = await scenario.Agent.PutJsonAsync($"/api/v1/policies/{draft.Id}", change with { Premium = 1m });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(700m, (await scenario.Agent.GetAsync<PolicyResponse>($"/api/v1/policies/{draft.Id}")).Premium);
    }

    [Fact]
    public async Task Of_many_simultaneous_edits_exactly_one_wins()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var draft = await scenario.PolicyAsync(PolicyStatus.Draft);
        var terms = scenario.NewPolicy();

        var responses = await Task.WhenAll(Enumerable.Range(1, 10).Select(i => scenario.Agent.PutJsonAsync(
            $"/api/v1/policies/{draft.Id}",
            new ChangePolicyRequest(draft.Version, terms.Type, i, terms.CoverageLimit, terms.StartDate, terms.EndDate))));
        var final = await scenario.Agent.GetAsync<PolicyResponse>($"/api/v1/policies/{draft.Id}");

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(9, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(draft.Version + 1, final.Version);
    }

    [Fact]
    public async Task An_admin_assigns_an_agent_and_only_agents_can_be_assigned()
    {
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var scenario = await PolicyScenario.CreateAsync(api);
        var newAgent = await api.CreateUserAsync(Roles.Agent);
        var adjuster = await api.CreateUserAsync(Roles.Adjuster);
        var path = $"/api/v1/admin/customers/{scenario.CustomerId}/agent";

        var refused = await admin.PutJsonAsync(path, new AssignAgentRequest(adjuster.Id));
        var assigned = await admin.PutJsonAsync(path, new AssignAgentRequest(newAgent.Id));
        var customers = await (await api.SignInAsync(newAgent)).GetAsync<List<CustomerResponse>>("/api/v1/customers");
        var agents = await admin.GetAsync<PagedResponse<UserResponse>>("/api/v1/admin/users?role=Agent&pageSize=100");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        Assert.Equal([scenario.CustomerId], customers.Select(customer => customer.Id));
        Assert.Contains(agents.Items, user => user.Id == newAgent.Id);
        Assert.All(agents.Items, user => Assert.Equal(Roles.Agent, user.Role));
    }

    [Fact]
    public async Task A_user_who_becomes_a_customer_can_be_given_policies()
    {
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var user = await api.CreateUserAsync(Roles.Adjuster);

        await admin.PutJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Customer));
        var count = await api.Database.SqlAsync(
            api.Database.Owner, """SELECT count(*) FROM "Customers" WHERE "UserId" = @p1""", user.Id);

        Assert.Equal(1, Convert.ToInt32(count, CultureInfo.InvariantCulture));
    }
}
