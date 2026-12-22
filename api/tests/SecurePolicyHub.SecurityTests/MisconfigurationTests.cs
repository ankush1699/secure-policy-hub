using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.Application;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API8:2023, security misconfiguration.</summary>
public class MisconfigurationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/v1/system/status")]
    [InlineData("/does-not-exist")]
    public async Task Every_response_carries_security_headers(string path)
    {
        var response = await api.CreateClient().GetAsync(path);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task An_unexpected_error_reveals_nothing_about_the_code()
    {
        using var broken = api.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddScoped<IDatabaseProbe, ExplodingProbe>()));

        var response = await broken.CreateClient().GetAsync("/api/v1/system/status");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("correlationId", body);
        Assert.DoesNotContain(ExplodingProbe.Secret, body);
        Assert.DoesNotContain(nameof(ExplodingProbe), body);
        Assert.DoesNotContain("   at ", body);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://app.example.test.evil.example")]
    [InlineData("http://app.example.test")]
    [InlineData("null")]
    public async Task Other_origins_get_no_cors_permission(string origin)
    {
        var response = await PreflightAsync(origin);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task The_configured_origin_gets_cors_permission()
    {
        var response = await PreflightAsync(ApiFactory.AllowedOrigin);

        Assert.Equal(ApiFactory.AllowedOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    public async Task Api_documentation_is_not_served_in_production(string path)
    {
        var response = await api.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("forged entry level=admin")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_suspicious_correlation_id_is_replaced(string supplied)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", supplied);

        var response = await api.CreateClient().SendAsync(request);

        Assert.NotEqual(supplied, response.Headers.GetValues("X-Correlation-ID").Single());
    }

    private Task<HttpResponseMessage> PreflightAsync(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/system/status");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        return api.CreateClient().SendAsync(request);
    }

    private sealed class ExplodingProbe : IDatabaseProbe
    {
        public const string Secret = "Password=super-secret";

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Secret);
    }
}
