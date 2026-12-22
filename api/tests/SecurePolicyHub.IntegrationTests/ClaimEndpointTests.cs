using System.Net;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

public class ClaimEndpointTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_small_claim_goes_from_submitted_to_paid_with_one_adjuster()
    {
        var scenario = await PolicyScenario.CreateAsync(api, "Clara Claimant");
        var policy = await scenario.PolicyAsync(coverage: 5_000m);
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);

        var submitted = await scenario.Customer.SubmitClaimAsync(policy.Id, 1_200.50m).ReadAsync<ClaimResponse>();
        var seen = await adjuster.GetAsync<ClaimResponse>($"/api/v1/claims/{submitted.Id}");
        var reviewed = await adjuster.TakeStepAsync(submitted, "review").ReadAsync<ClaimResponse>();
        var approved = await adjuster.TakeStepAsync(reviewed, "approve").ReadAsync<ClaimResponse>();
        var paid = await adjuster.TakeStepAsync(approved, "pay").ReadAsync<ClaimResponse>();
        var forCustomer = await scenario.Customer.GetAsync<ClaimResponse>($"/api/v1/claims/{submitted.Id}");
        var policyAfter = await scenario.Customer.GetAsync<PolicyResponse>($"/api/v1/policies/{policy.Id}");

        Assert.Equal((ClaimStatus.Submitted, 1_200.50m, "Clara Claimant"), (submitted.Status, submitted.Amount, submitted.CustomerName));
        Assert.Equal([ClaimAction.Review], seen.Actions);
        Assert.Equal([ClaimAction.Approve, ClaimAction.Reject], reviewed.Actions);
        Assert.Equal([ClaimAction.Pay], approved.Actions);
        Assert.Equal(ClaimStatus.Paid, paid.Status);
        Assert.Equal("Test Adjuster", Assert.Single(paid.Decisions).AdjusterName);
        Assert.Null(Assert.Single(forCustomer.Decisions).AdjusterName);
        Assert.Empty(forCustomer.Actions);
        Assert.Equal(3_799.50m, policyAfter.RemainingCoverage);
    }

    [Fact]
    public async Task A_rejected_claim_gives_its_coverage_back()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync(coverage: 1_000m);
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);
        var claim = await scenario.Customer.SubmitClaimAsync(policy.Id, 900m).ReadAsync<ClaimResponse>();

        var tooMuch = await scenario.Customer.SubmitClaimAsync(policy.Id, 200m);
        claim = await adjuster.TakeStepAsync(claim, "review").ReadAsync<ClaimResponse>();
        var rejected = await adjuster.TakeStepAsync(claim, "reject").ReadAsync<ClaimResponse>();
        var fits = await scenario.Customer.SubmitClaimAsync(policy.Id, 1_000m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMuch.StatusCode);
        Assert.Contains("remaining coverage of 100.00", await tooMuch.Content.ReadAsStringAsync());
        Assert.Equal("Not covered.", Assert.Single(rejected.Decisions).Reason);
        Assert.Equal(HttpStatusCode.Created, fits.StatusCode);
    }

    [Fact]
    public async Task A_claim_must_fall_into_the_period_of_an_active_policy()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var active = await scenario.PolicyAsync();
        var quoted = await scenario.PolicyAsync(PolicyStatus.Quoted);

        var before = await scenario.Customer.SubmitClaimAsync(active.Id, 1m, incidentDate: PolicyScenario.Today.AddDays(-1));
        var notActive = await scenario.Customer.SubmitClaimAsync(quoted.Id, 1m);

        Assert.Contains("outside the policy period", await before.Content.ReadAsStringAsync());
        Assert.Contains("only on a policy that is or was active", await notActive.Content.ReadAsStringAsync());
        Assert.All([before, notActive], r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode));
    }

    [Fact]
    public async Task A_document_can_be_uploaded_and_downloaded_unchanged()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var claim = await scenario.Customer.SubmitClaimAsync((await scenario.PolicyAsync()).Id, 1m).ReadAsync<ClaimResponse>();
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);

        var updated = await scenario.Customer.UploadAsync(claim.Id, "invoice.pdf", ClaimCalls.Pdf).ReadAsync<ClaimResponse>();
        var document = Assert.Single(updated.Documents);
        var download = await adjuster.GetAsync($"/api/v1/claims/{claim.Id}/documents/{document.Id}");

        Assert.Equal(ClaimCalls.Pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("invoice.pdf", download.Content.Headers.ContentDisposition?.FileName);
    }

    [Fact]
    public async Task The_list_can_be_filtered_by_status()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var first = await scenario.Customer.SubmitClaimAsync(policy.Id, 1m).ReadAsync<ClaimResponse>();
        var second = await scenario.Customer.SubmitClaimAsync(policy.Id, 2m).ReadAsync<ClaimResponse>();
        await (await api.SignInAsNewAsync(Roles.Adjuster)).TakeStepAsync(first, "review").ReadAsync<ClaimResponse>();

        var all = await scenario.Customer.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims");
        var submitted = await scenario.Customer.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims?status=Submitted");

        Assert.Equal([second.Id, first.Id], all.Items.Select(claim => claim.Id));
        Assert.Equal([second.Id], submitted.Items.Select(claim => claim.Id));
    }
}
