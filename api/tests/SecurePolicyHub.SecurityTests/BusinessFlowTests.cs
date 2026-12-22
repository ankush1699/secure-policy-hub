using System.Net;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API6:2023, abuse of business flows. The races use requests that really run in parallel.</summary>
public class BusinessFlowTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task One_adjuster_cannot_approve_a_large_claim_alone()
    {
        var (_, adjuster, claim) = await ReviewedClaimAsync(20_000m);

        var first = await adjuster.TakeStepAsync(claim, "approve").ReadAsync<ClaimResponse>();
        var again = await adjuster.TakeStepAsync(first, "approve");
        var second = await (await api.SignInAsNewAsync(Roles.Adjuster)).TakeStepAsync(first, "approve").ReadAsync<ClaimResponse>();

        Assert.Equal(ClaimStatus.UnderReview, first.Status);
        Assert.Empty(first.Actions);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal(ClaimStatus.Approved, second.Status);
    }

    [Fact]
    public async Task Parallel_approvals_by_one_adjuster_count_once()
    {
        var (_, adjuster, claim) = await ReviewedClaimAsync(20_000m);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => adjuster.TakeStepAsync(claim, "approve")));
        var after = await adjuster.GetAsync<ClaimResponse>($"/api/v1/claims/{claim.Id}");

        var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(response => response != winner), response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        Assert.Equal(ClaimStatus.UnderReview, after.Status);
        Assert.Single(after.Decisions);
    }

    [Fact]
    public async Task Of_two_simultaneous_second_decisions_one_counts()
    {
        var (_, adjuster, claim) = await ReviewedClaimAsync(20_000m);
        claim = await adjuster.TakeStepAsync(claim, "approve").ReadAsync<ClaimResponse>();
        var second = await api.SignInAsNewAsync(Roles.Adjuster);
        var third = await api.SignInAsNewAsync(Roles.Adjuster);

        var responses = await Task.WhenAll(second.TakeStepAsync(claim, "approve"), third.TakeStepAsync(claim, "reject"));
        var after = await adjuster.GetAsync<ClaimResponse>($"/api/v1/claims/{claim.Id}");

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, after.Decisions.Count);
    }

    [Fact]
    public async Task Parallel_claims_cannot_exceed_the_coverage()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync(coverage: 1_000m);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => scenario.Customer.SubmitClaimAsync(policy.Id, 300m)));
        var after = await scenario.Customer.GetAsync<PolicyResponse>($"/api/v1/policies/{policy.Id}");
        var claims = await scenario.Customer.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims");

        Assert.Equal(3, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(17, responses.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(3, claims.TotalCount);
        Assert.Equal(100m, after.RemainingCoverage);
    }

    [Fact]
    public async Task Sending_one_claim_many_times_in_parallel_creates_it_once()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync(coverage: 1_000m);
        var key = Guid.NewGuid().ToString();

        var claims = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => scenario.Customer.SubmitClaimAsync(policy.Id, 600m, key).ReadAsync<ClaimResponse>()));
        var after = await scenario.Customer.GetAsync<PolicyResponse>($"/api/v1/policies/{policy.Id}");

        Assert.Single(claims.Select(claim => claim.Id).Distinct());
        Assert.Equal(400m, after.RemainingCoverage);
    }

    [Fact]
    public async Task A_key_cannot_be_reused_for_another_claim()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var key = Guid.NewGuid().ToString();
        await scenario.Customer.SubmitClaimAsync(policy.Id, 100m, key).ReadAsync<ClaimResponse>();

        var changed = await scenario.Customer.SubmitClaimAsync(policy.Id, 101m, key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        Assert.Contains("different details", await changed.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_same_key_of_two_customers_does_not_collide()
    {
        var (first, second) = (await PolicyScenario.CreateAsync(api), await PolicyScenario.CreateAsync(api));
        var key = Guid.NewGuid().ToString();

        var one = await first.Customer.SubmitClaimAsync((await first.PolicyAsync()).Id, 1m, key).ReadAsync<ClaimResponse>();
        var two = await second.Customer.SubmitClaimAsync((await second.PolicyAsync()).Id, 1m, key).ReadAsync<ClaimResponse>();

        Assert.NotEqual(one.Id, two.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("has spaces and 'quotes'")]
    public async Task A_missing_or_strange_key_is_refused(string? key)
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();

        var response = key is null
            ? await scenario.Customer.PostJsonAsync(
                $"/api/v1/policies/{policy.Id}/claims", new SubmitClaimRequest(1m, PolicyScenario.Today, "Broken window"))
            : await scenario.Customer.SubmitClaimAsync(policy.Id, 1m, key);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_adjuster_cannot_handle_a_claim_from_their_own_time_as_a_customer()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var claim = await scenario.Customer.SubmitClaimAsync((await scenario.PolicyAsync()).Id, 1m).ReadAsync<ClaimResponse>();
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        await admin.PutJsonAsync($"/api/v1/admin/users/{scenario.CustomerUser.Id}/role", new ChangeRoleRequest(Roles.Adjuster));

        var promoted = await api.SignInAsync(scenario.CustomerUser);

        Assert.Equal(HttpStatusCode.NotFound, (await promoted.GetAsync($"/api/v1/claims/{claim.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await promoted.TakeStepAsync(claim, "review")).StatusCode);
    }

    [Fact]
    public async Task Claims_of_others_are_invisible()
    {
        var (victim, reviewer, claim) = await ReviewedClaimAsync(500m);
        claim = await victim.Customer.UploadAsync(claim.Id, "a.pdf", ClaimCalls.Pdf).ReadAsync<ClaimResponse>();
        var attacker = await PolicyScenario.CreateAsync(api);
        var otherAdjuster = await api.SignInAsNewAsync(Roles.Adjuster);
        var path = $"/api/v1/claims/{claim.Id}";
        var document = $"{path}/documents/{claim.Documents[0].Id}";

        HttpResponseMessage[] attempts =
        [
            await attacker.Customer.GetAsync(path),
            await attacker.Customer.GetAsync(document),
            await attacker.Customer.UploadAsync(claim.Id, "b.pdf", ClaimCalls.Pdf),
            await attacker.Customer.SubmitClaimAsync(claim.PolicyId, 1m),
            await otherAdjuster.GetAsync(path),
            await otherAdjuster.GetAsync(document),
            await otherAdjuster.TakeStepAsync(claim, "approve"),
        ];

        Assert.All(attempts, attempt => Assert.Equal(HttpStatusCode.NotFound, attempt.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await reviewer.GetAsync(document)).StatusCode);
    }

    private async Task<(PolicyScenario Scenario, HttpClient Adjuster, ClaimResponse Claim)> ReviewedClaimAsync(decimal amount)
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync(coverage: 100_000m);
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);
        var claim = await scenario.Customer.SubmitClaimAsync(policy.Id, amount).ReadAsync<ClaimResponse>();
        return (scenario, adjuster, await adjuster.TakeStepAsync(claim, "review").ReadAsync<ClaimResponse>());
    }
}
