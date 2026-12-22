using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Identity;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>OWASP API2:2023: a stolen password alone must not be enough.</summary>
public class MfaTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_correct_password_alone_gives_no_session()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var client = api.CreateClient();

        var response = await client.LoginAsync(admin.Email, TestUser.Password);
        var challenge = await response.ChallengeAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", challenge);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Null(response.SetCookieHeader());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task An_administrator_without_a_second_factor_can_only_set_one_up()
    {
        var admin = await AdminWithoutMfaAsync();
        var client = await api.SignInAsync(admin);

        var before = await client.GetAsync("/api/v1/admin/users");
        await client.EnableMfaAsync();
        await RefreshAsync(client);
        var after = await client.GetAsync("/api/v1/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        Assert.Equal("mfa_required", await CodeOfAsync(before));
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Fact]
    public async Task A_wrong_role_is_not_told_to_confirm()
    {
        var customer = await api.SignInAsNewAsync(Roles.Customer);

        Assert.Null(await CodeOfAsync(await customer.GetAsync("/api/v1/admin/users")));
    }

    [Fact]
    public async Task A_code_works_once_even_in_parallel()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var client = api.CreateClientWithoutCookies();
        var challenge = await (await client.LoginAsync(admin.Email, TestUser.Password)).ChallengeAsync();
        var code = MfaCalls.Code(TestUser.MfaSecret);

        // Four, because the fifth attempt would lock the account and hide the effect.
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.CompleteLoginAsync(challenge, code)));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, answers.Count(answer => answer.StatusCode == HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task A_recovery_code_works_once_and_is_stored_as_a_hash()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var (_, codes) = await (await api.SignInAsync(user)).EnableMfaAsync();
        var client = api.CreateClientWithoutCookies();
        var challenge = await (await client.LoginAsync(user.Email, TestUser.Password)).ChallengeAsync();

        var first = await client.CompleteLoginAsync(challenge, codes[0].ToLowerInvariant());
        var second = await client.CompleteLoginAsync(challenge, codes[0]);
        var plain = System.Text.Encoding.UTF8.GetBytes(codes[1].Replace("-", ""));
        var stored = await api.Database.SqlAsync(api.Database.Owner,
            """SELECT COUNT(*) FROM "RecoveryCodes" WHERE "UserId" = @p1 AND "CodeHash" = @p2""", user.Id, SHA256.HashData(plain));

        Assert.Equal(10, codes.Distinct().Count());
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal(1, Convert.ToInt32(stored));
    }

    [Fact]
    public async Task New_recovery_codes_replace_the_old_ones()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var signedIn = await api.SignInAsync(user);
        var (secret, old) = await signedIn.EnableMfaAsync();

        var replaced = await signedIn.MfaAsync("recovery-codes", MfaCalls.Code(secret));
        var codes = (await replaced.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes;
        var client = api.CreateClientWithoutCookies();
        var challenge = await (await client.LoginAsync(user.Email, TestUser.Password)).ChallengeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.CompleteLoginAsync(challenge, old[0])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.CompleteLoginAsync(challenge, codes[0])).StatusCode);
    }

    [Fact]
    public async Task Entering_the_password_again_does_not_allow_more_guesses()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var client = api.CreateClientWithoutCookies();
        var challenge = "";
        for (var i = 0; i < 5; i++)
        {
            challenge = await (await client.LoginAsync(admin.Email, TestUser.Password)).ChallengeAsync();
            await client.CompleteLoginAsync(challenge, "not-a-code");
        }

        var correct = await client.CompleteLoginAsync(challenge, MfaCalls.Code(TestUser.MfaSecret));

        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
    }

    [Fact]
    public async Task Only_a_real_challenge_is_accepted()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var signedIn = await api.SignInAsync(admin);
        var client = api.CreateClientWithoutCookies();
        var challenge = await (await client.LoginAsync(admin.Email, TestUser.Password)).ChallengeAsync();
        var code = MfaCalls.Code(TestUser.MfaSecret, 1);

        foreach (var forged in new[] { signedIn.DefaultRequestHeaders.Authorization!.Parameter!, challenge[..^4] + "AAAA", "x" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.CompleteLoginAsync(forged, code)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.CompleteLoginAsync(challenge, code)).StatusCode);
    }

    [Fact]
    public async Task Changing_a_role_needs_a_recent_code()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        var target = await api.CreateUserAsync(Roles.Customer);
        var client = await api.SignInAsync(admin);
        await api.Database.SqlAsync(api.Database.Owner,
            """UPDATE "Sessions" SET "MfaAt" = @p2 WHERE "UserId" = @p1""", admin.Id, DateTimeOffset.UtcNow.AddMinutes(-16));
        await RefreshAsync(client);

        var list = await client.GetAsync("/api/v1/admin/users");
        var tooOld = await ChangeRoleAsync(client, target);
        var confirmed = await client.MfaAsync("confirm", MfaCalls.Code(TestUser.MfaSecret, 1));
        await RefreshAsync(client);
        var recent = await ChangeRoleAsync(client, target);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal("mfa_required", await CodeOfAsync(tooOld));
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, recent.StatusCode);
    }

    [Fact]
    public async Task Setup_needs_the_password_and_cannot_replace_an_active_factor()
    {
        var client = await api.SignInAsNewAsync(Roles.Customer);

        var wrongPassword = await client.PostJsonAsync("/api/v1/auth/mfa/setup", new MfaSetupRequest("definitely not the password"));
        await client.EnableMfaAsync();
        var again = await client.PostJsonAsync("/api/v1/auth/mfa/setup", new MfaSetupRequest(TestUser.Password));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
    }

    [Fact]
    public async Task Turning_it_on_ends_other_sessions()
    {
        var user = await api.CreateUserAsync(Roles.Customer);
        var other = api.CreateClientWithoutCookies();
        var cookie = await other.LoginForCookieAsync(user);
        var client = await api.SignInAsync(user);

        await client.EnableMfaAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await other.RefreshAsync(cookie)).StatusCode);
        await RefreshAsync(client);
    }

    [Fact]
    public async Task Customers_may_turn_it_off_with_a_code_and_administrators_may_not()
    {
        var customer = await api.CreateUserAsync(Roles.Customer);
        var client = await api.SignInAsync(customer);
        var (secret, _) = await client.EnableMfaAsync();
        var admin = await api.SignInAsNewAsync(Roles.Admin);

        var wrongCode = await client.MfaAsync("disable", "not-a-code");
        var rightCode = await client.MfaAsync("disable", MfaCalls.Code(secret));
        var byAdmin = await admin.MfaAsync("disable", MfaCalls.Code(TestUser.MfaSecret, 1));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongCode.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, rightCode.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, byAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(customer.Email, TestUser.Password)).StatusCode);
    }

    [Fact]
    public void A_stored_secret_is_encrypted_and_bound_to_its_user()
    {
        var protector = new MfaSecretProtector(api.MfaKey);
        var (owner, other) = (Guid.NewGuid(), Guid.NewGuid());
        var stored = protector.Protect(owner, TestUser.MfaSecret);

        Assert.Equal(-1, stored.AsSpan().IndexOf(TestUser.MfaSecret));
        Assert.Equal(TestUser.MfaSecret, protector.Unprotect(owner, stored));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(other, stored));
    }

    /// <summary>The state of the very first administrator, and of a user who was just promoted.</summary>
    private async Task<TestUser> AdminWithoutMfaAsync()
    {
        var admin = await api.CreateUserAsync(Roles.Admin);
        await api.Database.SqlAsync(api.Database.Owner, """DELETE FROM "MfaSettings" WHERE "UserId" = @p1""", admin.Id);
        return admin;
    }

    private static async Task RefreshAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Origin", ApiFactory.AllowedOrigin);
        var session = await (await client.SendAsync(request)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }

    private static Task<HttpResponseMessage> ChangeRoleAsync(HttpClient client, TestUser user) =>
        client.PutAsJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Agent));

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        return problem.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
