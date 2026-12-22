namespace SecurePolicyHub.Api.Security;

/// <summary>Carries the refresh token. JavaScript cannot read it, and it travels only to the sign-in endpoints.</summary>
internal static class RefreshCookie
{
    // Browsers accept the __Secure- prefix only together with the Secure attribute.
    public const string Name = "__Secure-refresh";
    public const string Path = "/api/v1/auth";

    public static void Write(HttpResponse response, string token, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name, token, Options(expiresAt));

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options(null));

    private static CookieOptions Options(DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expiresAt,
        IsEssential = true,
    };
}
