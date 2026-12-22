using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>
/// OWASP API5:2023, broken function level authorization. Every endpoint is tried with every role.
/// Adding an endpoint without adding it here fails the build.
/// </summary>
public class RoleMatrixTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] Everyone = ["(public)"];
    private static readonly string[] SignedIn = [.. Roles.All];

    private static readonly Dictionary<string, string[]> Expected = new()
    {
        ["GET health/live"] = Everyone,
        ["GET health/ready"] = Everyone,
        ["ANY {*path}"] = Everyone,
        ["GET api/v1/system/status"] = Everyone,
        ["POST api/v1/auth/register"] = Everyone,
        ["POST api/v1/auth/login"] = Everyone,
        ["POST api/v1/auth/login/mfa"] = Everyone,
        ["POST api/v1/auth/refresh"] = Everyone,
        ["POST api/v1/auth/logout"] = Everyone,
        ["GET api/v1/auth/me"] = SignedIn,
        ["POST api/v1/auth/mfa/setup"] = SignedIn,
        ["POST api/v1/auth/mfa/enable"] = SignedIn,
        ["POST api/v1/auth/mfa/confirm"] = SignedIn,
        ["POST api/v1/auth/mfa/recovery-codes"] = SignedIn,
        ["POST api/v1/auth/mfa/disable"] = SignedIn,
        ["GET api/v1/policies"] = [Roles.Customer, Roles.Agent],
        ["GET api/v1/policies/{id:guid}"] = [Roles.Customer, Roles.Agent],
        ["POST api/v1/policies"] = [Roles.Agent],
        ["PUT api/v1/policies/{id:guid}"] = [Roles.Agent],
        ["POST api/v1/policies/{id:guid}/quote"] = [Roles.Agent],
        ["POST api/v1/policies/{id:guid}/activate"] = [Roles.Agent],
        ["POST api/v1/policies/{id:guid}/cancel"] = [Roles.Agent],
        ["POST api/v1/policies/{policyId:guid}/claims"] = [Roles.Customer],
        ["GET api/v1/claims"] = [Roles.Customer, Roles.Adjuster],
        ["GET api/v1/claims/{id:guid}"] = [Roles.Customer, Roles.Adjuster],
        ["POST api/v1/claims/{id:guid}/review"] = [Roles.Adjuster],
        ["POST api/v1/claims/{id:guid}/approve"] = [Roles.Adjuster],
        ["POST api/v1/claims/{id:guid}/reject"] = [Roles.Adjuster],
        ["POST api/v1/claims/{id:guid}/pay"] = [Roles.Adjuster],
        ["POST api/v1/claims/{id:guid}/documents"] = [Roles.Customer],
        ["GET api/v1/claims/{id:guid}/documents/{documentId:guid}"] = [Roles.Customer, Roles.Adjuster],
        ["GET api/v1/customers"] = [Roles.Agent],
        ["GET api/v1/reports/claims-summary"] = [Roles.Admin],
        ["GET api/v1/admin/audit-events"] = [Roles.Admin],
        ["GET api/v1/admin/customers"] = [Roles.Admin],
        ["PUT api/v1/admin/customers/{id:guid}/agent"] = [Roles.Admin],
        ["GET api/v1/admin/users"] = [Roles.Admin],
        ["PUT api/v1/admin/users/{id:guid}/role"] = [Roles.Admin],
    };

    [Fact]
    public void Every_endpoint_has_an_expectation() =>
        Assert.Equal(Expected.Keys.Order(), Endpoints().Select(endpoint => endpoint.Name).Order());

    [Fact]
    public void Only_the_listed_endpoints_are_public() =>
        Assert.Equal(
            Expected.Where(entry => entry.Value == Everyone).Select(entry => entry.Key).Order(),
            Endpoints().Where(endpoint => endpoint.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
                .Select(endpoint => endpoint.Name).Order());

    [Theory]
    [InlineData(null)]
    [InlineData(Roles.Customer)]
    [InlineData(Roles.Agent)]
    [InlineData(Roles.Adjuster)]
    [InlineData(Roles.Admin)]
    public async Task Each_role_reaches_only_its_own_endpoints(string? role)
    {
        var client = role is null ? api.CreateClient() : await api.SignInAsNewAsync(role);
        var mistakes = new List<string>();

        foreach (var (endpoint, allowed) in Expected.Where(entry => entry.Value != Everyone))
        {
            var status = (await client.SendAsync(RequestFor(endpoint))).StatusCode;
            var correct = role switch
            {
                null => status == HttpStatusCode.Unauthorized,
                _ when allowed.Contains(role) => status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden),
                _ => status == HttpStatusCode.Forbidden,
            };
            if (!correct)
            {
                mistakes.Add($"{role ?? "anonymous"}: {endpoint} answered {(int)status}");
            }
        }

        Assert.Empty(mistakes);
    }

    private static HttpRequestMessage RequestFor(string endpoint)
    {
        var (method, route) = (endpoint.Split(' ')[0], endpoint.Split(' ')[1]);
        var request = new HttpRequestMessage(new HttpMethod(method), "/" + Regex.Replace(route, @"\{\w+:guid\}", _ => Guid.NewGuid().ToString()));
        if (method == "POST" && route.EndsWith("/documents", StringComparison.Ordinal))
        {
            // Routing picks this endpoint only for form uploads.
            request.Content = new MultipartFormDataContent { { new ByteArrayContent([1]), "file", "a.pdf" } };
        }
        else if (method != "GET")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        return request;
    }

    private IEnumerable<(string Name, Endpoint Endpoint)> Endpoints() =>
        from endpoint in api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        let route = endpoint.RoutePattern.RawText!.TrimStart('/')
        from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
            ?? [route.StartsWith("health/", StringComparison.Ordinal) ? "GET" : "ANY"]
        select ($"{method} {route}", (Endpoint)endpoint);
}
