using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.TestSupport;

/// <summary>Plays the authenticator app.</summary>
public static class MfaCalls
{
    /// <param name="offset">1 is the next code. The server accepts it early, so a test need not wait.</param>
    public static string Code(byte[] secret, int offset = 0) =>
        Totp.CodeFor(secret, Totp.StepAt(DateTimeOffset.UtcNow) + offset);

    public static async Task<string> ChallengeAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<MfaChallengeResponse>())!.Challenge;

    public static Task<HttpResponseMessage> CompleteLoginAsync(this HttpClient client, string challenge, string code) =>
        client.PostJsonAsync("/api/v1/auth/login/mfa", new CompleteSignInRequest(challenge, code));

    public static Task<HttpResponseMessage> MfaAsync(this HttpClient client, string action, string code) =>
        client.PostJsonAsync($"/api/v1/auth/mfa/{action}", new MfaCodeRequest(code));

    /// <summary>Does the whole setup and returns the secret and the recovery codes.</summary>
    public static async Task<(byte[] Secret, IReadOnlyList<string> RecoveryCodes)> EnableMfaAsync(this HttpClient client)
    {
        var setup = await client.PostJsonAsync("/api/v1/auth/mfa/setup", new MfaSetupRequest(TestUser.Password));
        var secret = FromBase32((await setup.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<MfaSetup>())!.Secret);
        var enabled = await client.MfaAsync("enable", Code(secret, -1));
        return (secret, (await enabled.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes);
    }

    private static byte[] FromBase32(string text)
    {
        var bits = string.Concat(text.Select(letter =>
            Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(letter), 2).PadLeft(5, '0')));
        return [.. bits.Chunk(8).Where(part => part.Length == 8).Select(part => Convert.ToByte(new string(part), 2))];
    }
}
