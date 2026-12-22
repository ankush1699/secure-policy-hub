using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API3:2023, broken object property level authorization (mass assignment).</summary>
public class MassAssignmentTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("status", "Active")]
    [InlineData("ownerId", "00000000-0000-0000-0000-000000000001")]
    [InlineData("ownerUserId", "00000000-0000-0000-0000-000000000001")]
    [InlineData("number", "POL-CHOSEN")]
    [InlineData("id", "00000000-0000-0000-0000-000000000001")]
    [InlineData("version", 99)]
    public async Task A_field_the_caller_may_not_set_is_refused(string field, object value)
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var body = JsonSerializer.SerializeToNode(scenario.NewPolicy(), Json.Options)!.AsObject();
        body[field] = JsonValue.Create(JsonSerializer.SerializeToElement(value));

        var response = await scenario.Agent.PostJsonAsync("/api/v1/policies", body);
        var policies = await scenario.Agent.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"$.{field}", await response.Content.ReadAsStringAsync());
        Assert.Empty(policies.Items);
    }

    [Fact]
    public async Task Internal_user_ids_are_not_in_the_answer()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();

        var body = await (await scenario.Customer.GetAsync($"/api/v1/policies/{policy.Id}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain(scenario.AgentUser.Id.ToString(), body);
        Assert.DoesNotContain(scenario.CustomerUser.Id.ToString(), body);
    }
}
