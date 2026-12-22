using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>What PostgreSQL itself refuses when the application forgets to check. PostgreSQL only.</summary>
[Trait("Database", "Postgres")]
public class RowLevelSecurityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] ProtectedTables =
        ["Customers", "Policies", "Claims", "ClaimApprovals", "ClaimDocuments", "AuditEvents"];

    [Fact]
    public async Task Without_the_application_checks_the_database_still_hides_the_record()
    {
        var victim = await PolicyScenario.CreateAsync(api);
        var policy = await victim.PolicyAsync();
        var attacker = await api.SignInAsNewAsync(Roles.Customer);

        await using var careless = WithoutApplicationChecks(api.Database.App);
        await using var carelessAndUnprotected = WithoutApplicationChecks(api.Database.Owner);

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(careless, attacker));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(careless, victim.Customer));

        // The owner of the tables is exempt from row security. The attack succeeds, so nothing else stopped it above.
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(carelessAndUnprotected, attacker));

        async Task<HttpStatusCode> StatusAsync(WebApplicationFactory<Program> server, HttpClient caller)
        {
            var client = server.CreateClient();
            client.DefaultRequestHeaders.Authorization = caller.DefaultRequestHeaders.Authorization;
            return (await client.GetAsync($"/api/v1/policies/{policy.Id}")).StatusCode;
        }
    }

    [Fact]
    public async Task Every_table_with_customer_data_is_closed_when_nobody_is_signed_in()
    {
        await FiledClaimAsync();

        foreach (var table in ProtectedTables)
        {
            Assert.True(await CountAsync(api.Database.Owner, null, table) > 0, $"{table} should have rows for this test.");
            Assert.True(await CountAsync(api.Database.App, null, table) == 0, $"{table} shows rows to nobody.");
        }
    }

    [Fact]
    public async Task A_pooled_connection_does_not_remember_the_previous_user()
    {
        var first = await PolicyScenario.CreateAsync(api);
        await first.PolicyAsync();
        var second = await PolicyScenario.CreateAsync(api);
        await second.PolicyAsync();
        var onePhysicalConnection = new NpgsqlConnectionStringBuilder(api.Database.App) { MaxPoolSize = 1 }.ConnectionString;
        await using var server = api.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Database", onePhysicalConnection));

        foreach (var scenario in new[] { first, second, first })
        {
            var client = server.CreateClient();
            client.DefaultRequestHeaders.Authorization = scenario.Customer.DefaultRequestHeaders.Authorization;
            var policies = await client.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies");
            Assert.Equal(scenario.CustomerId, Assert.Single(policies.Items).CustomerId);
        }

        await using var scope = server.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.Policies.CountAsync());
    }

    [Theory]
    [InlineData("""UPDATE "Claims" SET "Status" = 'Approved' WHERE "Id" = @claim""")]
    [InlineData("""UPDATE "Claims" SET "Amount" = 9000 WHERE "Id" = @claim""")]
    [InlineData("""UPDATE "Policies" SET "CoverageLimit" = 1000000 WHERE "Id" = @policy""")]
    [InlineData("""UPDATE "Policies" SET "Status" = 'Cancelled' WHERE "Id" = @policy""")]
    [InlineData("""
        INSERT INTO "ClaimApprovals" ("Id", "ClaimId", "AdjusterId", "Decision", "DecidedAt")
        VALUES (gen_random_uuid(), @claim, @user, 'Approved', now())
        """)]
    [InlineData("""
        INSERT INTO "Policies" ("Id", "Number", "CustomerId", "Type", "Status", "Premium", "CoverageLimit", "ClaimedAmount", "StartDate", "EndDate", "CreatedAt", "Version")
        SELECT gen_random_uuid(), 'POL-MINE', "CustomerId", 'Home', 'Active', 1, 1000000, 0, "StartDate", "EndDate", now(), 1 FROM "Policies" WHERE "Id" = @policy
        """)]
    public async Task A_customer_cannot_decide_or_improve_their_own_records(string sql)
    {
        var (scenario, claim) = await FiledClaimAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(scenario.CustomerUser.Id, claim, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task What_the_application_needs_from_a_customer_still_works()
    {
        var (scenario, claim) = await FiledClaimAsync();

        Assert.Equal(1, await ExecuteAsync(
            scenario.CustomerUser.Id, claim, """UPDATE "Claims" SET "Version" = "Version" + 1 WHERE "Id" = @claim"""));
        Assert.Equal(1, await ExecuteAsync(
            scenario.CustomerUser.Id, claim, """UPDATE "Policies" SET "ClaimedAmount" = "ClaimedAmount" + 1 WHERE "Id" = @policy"""));
    }

    [Fact]
    public async Task A_stranger_changes_nothing()
    {
        var (_, claim) = await FiledClaimAsync();
        var stranger = await api.CreateUserAsync(Roles.Customer);

        Assert.Equal(0, await ExecuteAsync(
            stranger.Id, claim, """UPDATE "Claims" SET "Version" = "Version" + 1 WHERE "Id" = @claim"""));
        Assert.Equal(0, await ExecuteAsync(
            stranger.Id, claim, """UPDATE "Policies" SET "ClaimedAmount" = 0 WHERE "Id" = @policy"""));
    }

    [Fact]
    public async Task An_adjuster_cannot_change_the_amount_or_sign_for_someone_else()
    {
        var (_, claim) = await FiledClaimAsync();
        var adjuster = await api.CreateUserAsync(Roles.Adjuster);
        var other = await api.CreateUserAsync(Roles.Adjuster);

        foreach (var sql in new[]
        {
            """UPDATE "Claims" SET "Amount" = 1 WHERE "Id" = @claim""",
            $"""
            INSERT INTO "ClaimApprovals" ("Id", "ClaimId", "AdjusterId", "Decision", "DecidedAt")
            VALUES (gen_random_uuid(), @claim, '{other.Id}', 'Approved', now())
            """,
        })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(adjuster.Id, claim, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    [Fact]
    public async Task Losing_a_role_takes_effect_before_the_access_token_expires()
    {
        await FiledClaimAsync();
        var admin = await api.SignInAsNewAsync(Roles.Admin);
        var user = await api.CreateUserAsync(Roles.Adjuster);
        var adjuster = await api.SignInAsync(user);
        var before = await adjuster.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims");

        await admin.PutJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Customer));
        var after = await adjuster.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims");

        Assert.NotEmpty(before.Items);
        Assert.Empty(after.Items);
    }

    [Fact]
    public async Task Nobody_can_write_an_audit_event_in_another_name()
    {
        var (scenario, claim) = await FiledClaimAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(scenario.CustomerUser.Id, claim, $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAt", "UserId", "Action", "Outcome")
            VALUES (gen_random_uuid(), now(), '{scenario.AgentUser.Id}', 'ApproveClaim', 'Succeeded')
            """));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    private async Task<(PolicyScenario Scenario, ClaimResponse Claim)> FiledClaimAsync()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        var claim = await scenario.Customer.SubmitClaimAsync(policy.Id, 100m).ReadAsync<ClaimResponse>();
        await using var db = api.Database.CreateOwnerContext();

        // One row in each of the other tables, so that an empty answer means something.
        var stored = await db.Claims.SingleAsync(c => c.Id == claim.Id);
        stored.AddDocument("a.pdf", "application/pdf", 1, Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        var decided = await scenario.Customer.SubmitClaimAsync(policy.Id, 1m).ReadAsync<ClaimResponse>();
        var adjuster = await api.SignInAsNewAsync(Roles.Adjuster);
        var reviewed = await adjuster.TakeStepAsync(decided, "review").ReadAsync<ClaimResponse>();
        (await adjuster.TakeStepAsync(reviewed, "approve")).EnsureSuccessStatusCode();
        return (scenario, claim);
    }

    /// <summary>SQL as the API's role, with the given user set, as if the application had no checks at all.</summary>
    private async Task<int> ExecuteAsync(Guid userId, ClaimResponse claim, string sql)
    {
        await using var connection = await OpenAsync(api.Database.App, userId);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("claim", claim.Id);
        command.Parameters.AddWithValue("policy", claim.PolicyId);
        command.Parameters.AddWithValue("user", userId);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(string connectionString, Guid? userId, string table)
    {
        await using var connection = await OpenAsync(connectionString, userId);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\"", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString, Guid? userId)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT set_config('app.user_id', @user, false)", connection);
        command.Parameters.AddWithValue("user", userId?.ToString() ?? "");
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private WebApplicationFactory<Program> WithoutApplicationChecks(string connectionString) => api.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IPolicyService, CarelessPolicyService>();
            services.AddSingleton<IAuthorizationHandler, AllowEverything>();
        });
    });

    /// <summary>The classic mistake: loads by ID and never asks whose record it is.</summary>
    private sealed class CarelessPolicyService(AppDbContext db) : IPolicyService
    {
        public async Task<PolicyDetails?> FindAsync(Caller caller, Guid id, CancellationToken cancellationToken) =>
            await db.Policies.SingleOrDefaultAsync(policy => policy.Id == id, cancellationToken) is { } policy
                ? new PolicyDetails(
                    policy.Id, policy.Number, new CustomerSummary(policy.CustomerId, "?"), policy.Status,
                    new PolicyTerms(policy.Type, policy.Premium, policy.CoverageLimit, policy.StartDate, policy.EndDate),
                    0, policy.Version, caller.UserId, null)
                : null;

        public Task<PagedResult<PolicyDetails>> ListAsync(Caller caller, PolicyFilter filter, PageRequest page, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PolicyDetails?> CreateAsync(Caller caller, Guid customerId, PolicyTerms terms, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PolicyDetails?> ChangeAsync(Caller caller, Guid id, int version, PolicyTerms terms, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PolicyDetails?> ChangeStatusAsync(Caller caller, Guid id, int version, PolicyAction action, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CustomerSummary>> ListCustomersAsync(Caller caller, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class AllowEverything : IAuthorizationHandler
    {
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            foreach (var requirement in context.PendingRequirements.ToList())
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }
}
