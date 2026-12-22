using System.Net;
using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application.Reports;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

/// <summary>The same expectations for the PostgreSQL function and the SQL Server procedure.</summary>
public class ClaimsReportTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Claims_are_totalled_per_policy_type_within_the_period()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);
        await FileAsync(100m, null);
        await FileAsync(200m, "approve");
        await FileAsync(300.50m, "approve");
        await FileAsync(400m, "reject");
        var old = await FileAsync(5m, null);
        await using (var db = api.Database.CreateOwnerContext())
        {
            // The last moment of the day before, in UTC.
            var yesterday = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddTicks(-10);
            await db.Claims.Where(c => c.Id == old.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.SubmittedAt, yesterday));

            // Decided exactly two and four hours after they were filed; the rejected one after three.
            foreach (var claim in await db.Claims.AsNoTracking().Include(c => c.Approvals).Where(c => c.Approvals.Any()).ToListAsync())
            {
                var hours = claim.Amount switch { 200m => 2, 300.50m => 4, _ => 3 };
                await db.Set<Domain.Claims.ClaimApproval>().Where(a => a.ClaimId == claim.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(a => a.DecidedAt, claim.SubmittedAt.AddHours(hours)));
            }
        }

        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var rows = await admin.GetAsync<ClaimsSummaryRow[]>(
            $"/api/v1/reports/claims-summary?from={PolicyScenario.Today:O}&to={PolicyScenario.Today:O}");

        Assert.Equal(new ClaimsSummaryRow("Home", 4, 1, 2, 1, 1000.50m, 500.50m, 3.0m), Assert.Single(rows));

        async Task<ClaimResponse> FileAsync(decimal amount, string? decision)
        {
            var claim = await scenario.Customer.SubmitClaimAsync(policy.Id, amount).ReadAsync<ClaimResponse>();
            if (decision is not null)
            {
                claim = await adjuster.TakeStepAsync(claim, "review").ReadAsync<ClaimResponse>();
                (await adjuster.TakeStepAsync(claim, decision)).EnsureSuccessStatusCode();
            }

            return claim;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-01-01")]
    [InlineData("?from=2026-02-01&to=2026-01-01")]
    [InlineData("?from=2026-01-01'--&to=2026-02-01")]
    public async Task An_unusable_period_is_refused(string query)
    {
        var admin = await api.SignInAsNewAsync(Roles.Admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/reports/claims-summary" + query)).StatusCode);
    }
}
