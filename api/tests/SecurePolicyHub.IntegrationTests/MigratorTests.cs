using System.Net;
using SecurePolicyHub.Domain;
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
}
