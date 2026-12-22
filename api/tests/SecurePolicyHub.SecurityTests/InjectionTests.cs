using System.Net;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

public class InjectionTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("' OR '1'='1")]
    [InlineData("'; DROP TABLE \"Policies\"; --")]
    [InlineData("x' UNION SELECT \"PasswordHash\" FROM \"Users\" --")]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("\\")]
    public async Task Sql_in_the_search_box_is_only_text(string search)
    {
        var victim = await PolicyScenario.CreateAsync(api);
        await victim.PolicyAsync();
        var attacker = await PolicyScenario.CreateAsync(api);
        await attacker.PolicyAsync();

        var found = await attacker.Customer.GetAsync<PagedResponse<PolicyResponse>>(
            $"/api/v1/policies?search={Uri.EscapeDataString(search)}");
        var own = await attacker.Customer.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies");

        Assert.Empty(found.Items);
        Assert.Single(own.Items);
    }

    [Theory]
    [InlineData("sort", "Premium; DROP TABLE \"Policies\"")]
    [InlineData("sort", "(SELECT 1)")]
    [InlineData("sort", "CustomerId")]
    [InlineData("sort", "99")]
    [InlineData("status", "Active' OR '1'='1")]
    [InlineData("descending", "false; --")]
    [InlineData("page", "1 OR 1=1")]
    public async Task Parameters_outside_the_allowed_values_are_refused(string parameter, string value)
    {
        var scenario = await PolicyScenario.CreateAsync(api);

        var response = await scenario.Agent.GetAsync($"/api/v1/policies?{parameter}={Uri.EscapeDataString(value)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
