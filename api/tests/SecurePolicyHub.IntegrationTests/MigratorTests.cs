using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Hosting;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

public class MigratorTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_first_admin_is_created_once()
    {
        await api.RunMigratorAsync(("FirstAdmin:Email", "first@example.test"), ("FirstAdmin:Password", TestUser.Password));
        await api.RunMigratorAsync(("FirstAdmin:Email", "second@example.test"), ("FirstAdmin:Password", TestUser.Password));
        var client = api.CreateClient();

        var first = await client.LoginAsync("first@example.test", TestUser.Password);
        var second = await client.LoginAsync("second@example.test", TestUser.Password);

        Assert.Contains($"\"role\":\"{Roles.Admin}\"", await first.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
    }

    [Fact]
    public async Task Demo_data_is_added_once_and_shows_every_kind_of_claim()
    {
        await api.RunMigratorAsync(Environments.Development, ("Demo:Password", TestUser.Password));
        await api.RunMigratorAsync(Environments.Development, ("Demo:Password", TestUser.Password));
        var client = api.CreateClient();
        var login = await client.LoginAsync("carla@demo.example.test", TestUser.Password);
        var session = await login.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.AccessToken);

        var policies = await client.GetAsync<PagedResponse<PolicyResponse>>("/api/v1/policies");
        var claims = await client.GetAsync<PagedResponse<ClaimResponse>>("/api/v1/claims");

        Assert.Equal(3, policies.TotalCount);
        Assert.Equal(
            [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.Paid], claims.Items.Select(claim => claim.Status).Order());
    }

    [Fact]
    public async Task Demo_accounts_never_reach_production()
    {
        await using var fresh = new ApiFactory();
        await fresh.InitializeAsync();
        await fresh.RunMigratorAsync(Environments.Production, ("Demo:Password", TestUser.Password));

        var login = await fresh.CreateClient().LoginAsync("carla@demo.example.test", TestUser.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}
