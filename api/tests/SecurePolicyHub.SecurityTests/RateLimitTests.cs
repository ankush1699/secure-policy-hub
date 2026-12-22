using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API4:2023, unrestricted resource consumption.</summary>
public class RateLimitTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_burst_of_sign_ins_is_stopped_and_told_when_to_retry()
    {
        using var limited = api.WithWebHostBuilder(host => host.UseSetting("RateLimits:Credentials", "3"));
        var client = limited.CreateClient();

        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage last = null!;
        for (var i = 0; i < 4; i++)
        {
            last = await client.LoginAsync($"user{i}@example.test", "some password here");
            statuses.Add(last.StatusCode);
        }

        Assert.Equal([.. Enumerable.Repeat(HttpStatusCode.Unauthorized, 3), HttpStatusCode.TooManyRequests], statuses);
        Assert.InRange(last.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.Equal("application/problem+json", last.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_faked_forwarding_header_does_not_give_a_fresh_allowance()
    {
        // The in-memory server has no network, so give every request a real sender address.
        using var limited = api.WithWebHostBuilder(host => host
            .UseSetting("RateLimits:Credentials", "3")
            .ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new FixedAddress("198.51.100.7"))));
        var client = limited.CreateClient();

        HttpResponseMessage last = null!;
        for (var i = 0; i < 4; i++)
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", $"203.0.113.{i}");
            last = await client.LoginAsync("user@example.test", "some password here");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
    }

    [Theory]
    [InlineData("pageSize=100000")]
    [InlineData("pageSize=0")]
    [InlineData("page=-1")]
    public async Task An_unreasonable_page_is_refused(string query)
    {
        var admin = await api.SignInAsNewAsync(Domain.Roles.Admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/v1/admin/users?{query}")).StatusCode);
    }

    private sealed class FixedAddress(string address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(address);
                return following(context);
            });
            next(app);
        };
    }
}
