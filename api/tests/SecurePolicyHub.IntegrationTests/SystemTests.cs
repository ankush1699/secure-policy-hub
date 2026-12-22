using System.Net;
using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

public class SystemTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_report_healthy(string path)
    {
        var response = await api.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Status_reports_a_reachable_database()
    {
        var status = await api.CreateClient().GetFromJsonAsync<SystemStatusResponse>("/api/v1/system/status");

        Assert.NotNull(status);
        Assert.True(status.ApiAvailable);
        Assert.True(status.DatabaseAvailable);
    }

    [Fact]
    public async Task A_valid_correlation_id_is_returned()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-ID", "order-12345678");

        var response = await api.CreateClient().SendAsync(request);

        Assert.Equal("order-12345678", response.Headers.GetValues("X-Correlation-ID").Single());
    }
}
