using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Identity;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API2:2023, broken authentication: passwords, sessions and the refresh cookie.</summary>
public class BrokenAuthenticationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string WrongPassword = "definitely not the password";

    [Fact]
    public async Task Replaying_a_used_refresh_token_ends_the_whole_session()
    {
        var client = api.CreateClientWithoutCookies();
        var stolen = await client.LoginForCookieAsync(await api.CreateUserAsync(Roles.Customer));
        var current = (await client.RefreshAsync(stolen)).RefreshCookie();

        var replay = await client.RefreshAsync(stolen);
        var afterReplay = await client.RefreshAsync(current);

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Replay_ends_only_the_affected_session()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClientWithoutCookies();
        var laptop = await client.LoginForCookieAsync(user);
        var phone = await client.LoginForCookieAsync(user);

        await client.RefreshAsync(laptop);
        await client.RefreshAsync(laptop);

        Assert.Equal(HttpStatusCode.OK, (await client.RefreshAsync(phone)).StatusCode);
    }

    [Fact]
    public async Task Parallel_use_of_one_refresh_token_succeeds_at_most_once_and_leaves_no_live_token()
    {
        var client = api.CreateClientWithoutCookies();
        var cookie = await client.LoginForCookieAsync(await api.CreateUserAsync(Roles.Customer));

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.RefreshAsync(cookie)));
        var winners = responses.Where(response => response.StatusCode == HttpStatusCode.OK).ToList();

        Assert.Single(winners);
        Assert.All(responses.Except(winners), response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(winners[0].RefreshCookie())).StatusCode);
    }

    [Fact]
    public async Task Signing_out_makes_the_refresh_token_useless()
    {
        var client = api.CreateClientWithoutCookies();
        var cookie = await client.LoginForCookieAsync(await api.CreateUserAsync(Roles.Customer));

        var signedOut = await client.PostWithCookieAsync("/api/v1/auth/logout", cookie);

        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", signedOut.SetCookieHeader());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(cookie)).StatusCode);
    }

    [Fact]
    public async Task An_expired_session_cannot_be_refreshed()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClientWithoutCookies();
        var cookie = await client.LoginForCookieAsync(user);
        await api.Database.SqlAsync(
            api.Database.Owner, """UPDATE "Sessions" SET "ExpiresAt" = @p2 WHERE "UserId" = @p1""", user.Id, DateTimeOffset.UtcNow.AddSeconds(-1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(cookie)).StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("null")]
    [InlineData(null)]
    public async Task Another_website_cannot_use_the_refresh_cookie(string? origin)
    {
        var client = api.CreateClientWithoutCookies();
        var cookie = await client.LoginForCookieAsync(await api.CreateUserAsync(Roles.Customer));

        var refresh = await client.RefreshAsync(cookie, origin);
        var logout = await client.PostWithCookieAsync("/api/v1/auth/logout", cookie, origin);

        Assert.Equal(HttpStatusCode.Forbidden, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, logout.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.RefreshAsync(cookie)).StatusCode);
    }

    [Fact]
    public async Task The_refresh_cookie_is_out_of_reach_for_scripts_other_sites_and_other_paths()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var response = await api.CreateClientWithoutCookies().LoginAsync(user.Email, TestUser.Password);
        var header = response.SetCookieHeader()!;

        Assert.Contains("; secure", header);
        Assert.Contains("; httponly", header);
        Assert.Contains("; samesite=strict", header);
        Assert.Contains("; path=/api/v1/auth", header);
        Assert.DoesNotContain(response.RefreshCookie()!, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_database_holds_only_a_hash_of_the_refresh_token()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var cookie = await api.CreateClientWithoutCookies().LoginForCookieAsync(user);

        var stored = (byte[]?)await api.Database.SqlAsync(api.Database.Owner, """
            SELECT t."TokenHash" FROM "RefreshTokens" t JOIN "Sessions" s ON s."Id" = t."SessionId" WHERE s."UserId" = @p1
            """, user.Id);

        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(cookie)), stored);
    }

    [Fact]
    public async Task An_unknown_user_a_wrong_password_and_a_locked_account_look_the_same()
    {
        var locked = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClientWithoutCookies();
        for (var i = 0; i < 5; i++)
        {
            await client.LoginAsync(locked.Email, WrongPassword);
        }

        var known = await api.CreateUserAsync(Roles.Customer);
        var answers = new[]
        {
            await client.LoginAsync(known.Email, WrongPassword),
            await client.LoginAsync("nobody@example.test", WrongPassword),
            await client.LoginAsync(locked.Email, TestUser.Password),
        };
        var bodies = await Task.WhenAll(answers.Select(async answer =>
            (await answer.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode));
        Assert.Single(bodies.Select(body => (body.Title, body.Detail, body.Type)).Distinct());
    }

    [Fact]
    public async Task An_unknown_user_costs_as_much_hashing_as_a_known_one()
    {
        var hasher = new CountingHasher();
        using var counted = api.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddSingleton<IPasswordHasher<AppUser>>(hasher)));
        var client = counted.CreateClient();
        var user = await api.CreateUserAsync(Roles.Customer);

        await client.LoginAsync(user.Email, WrongPassword);
        var forKnown = hasher.Verifications;
        await client.LoginAsync("nobody@example.test", WrongPassword);

        Assert.Equal(1, forKnown);
        Assert.Equal(2, hasher.Verifications);
    }

    [Fact]
    public async Task Parallel_guesses_cannot_get_past_the_lockout()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClientWithoutCookies();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.LoginAsync(user.Email, WrongPassword)));

        var response = await client.LoginAsync(user.Email, TestUser.Password);
        var lockedAttempts = api.Logs.Lines.Count(line => line.Contains(user.Id.ToString()) && line.Contains("result: Locked"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(20 - 5 + 1, lockedAttempts);
    }

    [Fact]
    public async Task Registration_cannot_choose_a_role()
    {
        var email = $"wannabe-{Guid.NewGuid():N}@example.test";
        var client = api.CreateClient();

        var response = await client.PostJsonAsync("/api/v1/auth/register",
            new { email, password = TestUser.Password, fullName = "Wanda Wannabe", role = Roles.Admin });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("SecurePolicyHub", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(email, TestUser.Password)).StatusCode);
    }

    [Fact]
    public async Task Logs_contain_no_password_token_or_email()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var client = api.CreateClientWithoutCookies();
        var login = await client.LoginAsync(user.Email, TestUser.Password);
        var session = await login.Content.ReadFromJsonAsync<SessionResponse>();
        await client.LoginAsync(user.Email, WrongPassword);
        await client.RefreshAsync(login.RefreshCookie());
        await client.RefreshAsync(login.RefreshCookie());
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        await client.SendAsync(request);

        var log = string.Join('\n', api.Logs.Lines);

        Assert.Contains(user.Id.ToString(), log);
        Assert.DoesNotContain(TestUser.Password, log);
        Assert.DoesNotContain(WrongPassword, log);
        Assert.DoesNotContain(login.RefreshCookie()!, log);
        Assert.DoesNotContain(session.AccessToken, log);
        Assert.DoesNotContain(user.Email, log, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CountingHasher : IPasswordHasher<AppUser>
    {
        private readonly PasswordHasher<AppUser> _real = new();

        public int Verifications { get; private set; }

        public string HashPassword(AppUser user, string password) => _real.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(AppUser user, string hashedPassword, string providedPassword)
        {
            Verifications++;
            return _real.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
