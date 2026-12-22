using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.IntegrationTests;

public class AuthTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_new_customer_can_register_sign_in_and_see_their_profile()
    {
        var client = api.CreateClient();
        var email = $"new-{Guid.NewGuid():N}@example.test";

        var registered = await client.PostAsJsonAsync(
            "/api/v1/auth/register", new RegisterRequest(email, TestUser.Password, "Nora New"));
        var session = await (await client.LoginAsync(email.ToUpperInvariant(), TestUser.Password))
            .Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        var me = await client.GetFromJsonAsync<UserResponse>("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.NoContent, registered.StatusCode);
        Assert.Equal(new UserResponse(session.User.Id, email, "Nora New", Roles.Customer), me);
        Assert.InRange(session.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Theory]
    [InlineData("short", "Password")]
    [InlineData("aaaaaaaaaaaaaaaa", "password")]
    public async Task A_weak_password_is_refused_next_to_its_field(string password, string field)
    {
        var response = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/register", new RegisterRequest("weak@example.test", password, "Will Weak"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\":", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task One_address_can_register_only_once_even_in_parallel()
    {
        var client = api.CreateClient();
        var request = new RegisterRequest($"twice-{Guid.NewGuid():N}@example.test", TestUser.Password, "Tess Twice");

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => client.PostAsJsonAsync("/api/v1/auth/register", request)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Refreshing_gives_a_new_token_and_a_new_cookie()
    {
        var client = api.CreateClientWithoutCookies();
        var first = await client.LoginForCookieAsync(await api.CreateUserAsync(Roles.Agent));

        var response = await client.RefreshAsync(first);
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>();
        var next = await client.RefreshAsync(response.RefreshCookie());

        Assert.NotEqual(first, response.RefreshCookie());
        Assert.Equal(Roles.Agent, session!.User.Role);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task An_admin_changes_a_role_and_the_user_is_signed_out()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var userClient = api.CreateClientWithoutCookies();
        var cookie = await userClient.LoginForCookieAsync(user);
        var admin = await api.SignInAsNewAsync(Roles.Admin);

        var changed = await admin.PutAsJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Agent));
        var refreshed = await userClient.RefreshAsync(cookie);
        var session = await (await userClient.LoginAsync(user.Email, TestUser.Password)).Content.ReadFromJsonAsync<SessionResponse>();

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshed.StatusCode);
        Assert.Equal(Roles.Agent, session!.User.Role);
    }

    [Fact]
    public async Task An_admin_cannot_change_their_own_role_or_that_of_an_unknown_user()
    {
        var self = await api.CreateUserAsync(Roles.Admin);
        var admin = await api.SignInAsync(self);
        var request = new ChangeRoleRequest(Roles.Customer);

        var own = await admin.PutAsJsonAsync($"/api/v1/admin/users/{self.Id}/role", request);
        var unknown = await admin.PutAsJsonAsync($"/api/v1/admin/users/{Guid.NewGuid()}/role", request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, own.StatusCode);
        Assert.Contains("your own role", await own.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task The_user_list_is_paged()
    {
        await api.CreateUserAsync(Roles.Customer);
        var admin = await api.SignInAsNewAsync(Roles.Admin);

        var page = await admin.GetFromJsonAsync<PagedResponse<UserResponse>>("/api/v1/admin/users?page=2&pageSize=1");

        Assert.Single(page!.Items);
        Assert.True(page.TotalCount >= 2);
    }
}
