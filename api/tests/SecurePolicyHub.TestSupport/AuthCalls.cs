using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;

namespace SecurePolicyHub.TestSupport;

/// <summary>Sign-in calls that handle the refresh cookie by hand, so a test can replay or change it.</summary>
public static class AuthCalls
{
    public const string CookieName = "__Secure-refresh";

    public static HttpClient CreateClientWithoutCookies(this ApiFactory api) =>
        api.CreateClient(new() { HandleCookies = false, BaseAddress = new Uri("https://localhost") });

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new SignInRequest(email, password));

    public static async Task<string> LoginForCookieAsync(this HttpClient client, TestUser user) =>
        (await client.LoginAsync(user.Email, TestUser.Password)).EnsureSuccessStatusCode().RefreshCookie()!;

    public static Task<HttpResponseMessage> PostWithCookieAsync(
        this HttpClient client, string path, string? cookie, string? origin = ApiFactory.AllowedOrigin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> RefreshAsync(this HttpClient client, string? cookie, string? origin = ApiFactory.AllowedOrigin) =>
        client.PostWithCookieAsync("/api/v1/auth/refresh", cookie, origin);

    public static string? SetCookieHeader(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.Single() : null;

    public static string? RefreshCookie(this HttpResponseMessage response) =>
        response.SetCookieHeader()?.Split(';')[0].Split('=', 2)[1] is { Length: > 0 } value ? value : null;
}
