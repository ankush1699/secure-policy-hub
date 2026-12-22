using System.Net;
using System.Text.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application.Auditing;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>Who did what can be found out afterwards, including what was refused.</summary>
public class AuditTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Asking_for_someone_elses_policy_leaves_a_trace()
    {
        var victim = await PolicyScenario.CreateAsync(api);
        var policy = await victim.PolicyAsync();
        var attacker = await api.CreateUserAsync(Roles.Customer, "Mallory");
        var client = await api.SignInAsync(attacker);

        var response = await client.GetAsync($"/api/v1/policies/{policy.Id}");
        var trace = Assert.Single(await EventsAsync(attacker.Id, AuditOutcome.Denied));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("GET api/v1/policies/{id:guid}", trace.Action);
        Assert.Equal(policy.Id, trace.SubjectId);
        Assert.Equal("Mallory", trace.UserName);
        Assert.Equal(response.Headers.GetValues("X-Correlation-ID").Single(), trace.CorrelationId);
    }

    [Fact]
    public async Task Calling_an_endpoint_of_another_role_leaves_a_trace()
    {
        var customer = await api.CreateUserAsync(Roles.Customer);
        var client = await api.SignInAsync(customer);

        var response = await client.GetAsync("/api/v1/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("GET api/v1/admin/users", Assert.Single(await EventsAsync(customer.Id, AuditOutcome.Denied)).Action);
    }

    [Fact]
    public async Task Sign_ins_are_recorded_whether_they_work_or_not()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClient();
        await client.PostJsonAsync("/api/v1/auth/login", new SignInRequest(user.Email, "not the password"));
        await client.PostJsonAsync("/api/v1/auth/login", new SignInRequest(user.Email, TestUser.Password));

        var events = (await EventsAsync()).Where(entry => entry.SubjectId == user.Id).ToList();

        Assert.Equal(["SignIn", "SignIn"], events.Select(entry => entry.Action));
        Assert.Equal([AuditOutcome.Succeeded, AuditOutcome.Denied], events.Select(entry => entry.Outcome));
    }

    [Fact]
    public async Task Every_decision_about_a_claim_names_the_person_who_made_it()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var claim = await scenario.Customer.SubmitClaimAsync(policy.Id, 100m).ReadAsync<ClaimResponse>();
        var adjuster = await api.CreateUserAsync(Roles.Adjuster);
        var client = await api.SignInAsync(adjuster);
        claim = await client.TakeStepAsync(claim, "review").ReadAsync<ClaimResponse>();
        claim = await client.TakeStepAsync(claim, "approve").ReadAsync<ClaimResponse>();

        // Refused by a business rule, so nothing changed and there is no event either.
        var again = await client.TakeStepAsync(claim, "approve");
        var events = (await EventsAsync()).Where(entry => entry.SubjectId == claim.Id).Select(entry => (entry.Action, entry.UserId));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal(
            [("ApproveClaim", adjuster.Id), ("ReviewClaim", adjuster.Id), ("SubmitClaim", scenario.CustomerUser.Id)],
            events.Select(entry => (entry.Action, entry.UserId!.Value)));
    }

    [Fact]
    public async Task A_role_change_records_both_roles()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var user = await api.CreateUserAsync(Roles.Customer);
        await (await api.SignInAsync(admin)).PutJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Agent));

        var change = Assert.Single(await EventsAsync(admin.Id), entry => entry.Action == "ChangeRole");

        Assert.Equal((user.Id, "Customer to Agent"), (change.SubjectId, change.Details));
    }

    [Fact]
    public async Task The_stored_log_contains_no_personal_data_or_secrets()
    {
        var user = await api.CreateUserAsync(Roles.Customer, "Unusual Name");
        var client = await api.SignInAsync(user);
        await client.GetAsync("/api/v1/admin/users?role=Unusual");
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;

        await using var db = api.Database.CreateOwnerContext();
        var everything = JsonSerializer.Serialize(db.AuditEvents.ToList());

        Assert.Contains(user.Id.ToString(), everything, StringComparison.Ordinal);
        Assert.All([user.Email, "Unusual", TestUser.Password, token],
            secret => Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Newest first, as an administrator sees them.</summary>
    private async Task<IReadOnlyList<AuditEntry>> EventsAsync(Guid? userId = null, AuditOutcome? outcome = null)
    {
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var page = await admin.GetAsync<PagedResponse<AuditEntry>>(
            $"/api/v1/admin/audit-events?pageSize=100&userId={userId}&outcome={outcome}");
        return page.Items;
    }
}
