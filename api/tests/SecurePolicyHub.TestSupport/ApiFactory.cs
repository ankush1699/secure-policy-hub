using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Identity;
using SecurePolicyHub.Migrator;
using Xunit;

namespace SecurePolicyHub.TestSupport;

public sealed record TestUser(Guid Id, string Email, string Role)
{
    public const string Password = "correct horse battery staple";

    /// <summary>The authenticator secret of every administrator that CreateUserAsync makes.</summary>
    public static readonly byte[] MfaSecret = "12345678901234567890"u8.ToArray();
}

/// <summary>
/// Runs the real API in memory, in Production mode, against a real database. As in
/// production, the schema is created by the migrator and the API connects with its limited role.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AllowedOrigin = "https://app.example.test";

    private TestDatabase? _database;

    public ApiFactory() => ClientOptions.BaseAddress = new Uri("https://localhost");

    /// <summary>The key this API signs with. Tests use it to forge tokens that are wrong in one single way.</summary>
    public ECDsa SigningKey { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public MfaOptions MfaKey { get; } = new() { EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };

    public CapturedLogs Logs { get; } = new();

    public string DocumentsDirectory { get; } = Path.Combine(Path.GetTempPath(), $"documents-{Guid.NewGuid():N}");

    public TestDatabase Database => _database ?? throw new InvalidOperationException("Not initialized.");

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync();
        await RunMigratorAsync();
    }

    public Task RunMigratorAsync(params (string Key, string Value)[] settings) =>
        RunMigratorAsync(Environments.Production, settings);

    public async Task RunMigratorAsync(string environment, params (string Key, string Value)[] settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value))
                .Append(new("ConnectionStrings:Database", Database.Owner))
                .Append(new("Database:Provider", Database.Provider.ToString())))
            .Build());
        services.AddLogging();
        services.AddInfrastructure();
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddScoped<DatabaseSetup>();
        services.AddScoped<DemoData>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseSetup>().RunAsync(CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<DemoData>().AddAsync(CancellationToken.None);
    }

    public async Task<TestUser> CreateUserAsync(string role, string? fullName = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@example.test";
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email, FullName = fullName ?? $"Test {role}" };

        Assert.True((await users.CreateAsync(user, TestUser.Password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (role == Roles.Customer)
        {
            db.Customers.Add(Customer.For(user.Id));
            await db.SaveChangesAsync();
        }

        // Administrators can do nothing without a second factor.
        if (role == Roles.Admin)
        {
            DateTimeOffset? now = DateTimeOffset.UtcNow;
            var secret = new MfaSecretProtector(MfaKey).Protect(user.Id, TestUser.MfaSecret);
            db.MfaSettings.Add(new MfaSettings { UserId = user.Id, ProtectedSecret = secret });
            await db.SaveChangesAsync();
            await db.MfaSettings.Where(mfa => mfa.UserId == user.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(mfa => mfa.EnabledAt, now));
        }

        return new TestUser(user.Id, email, role);
    }

    /// <summary>A client that is signed in as the given user.</summary>
    public async Task<HttpClient> SignInAsync(TestUser user)
    {
        var client = CreateClient();
        var response = await client.LoginAsync(user.Email, TestUser.Password);
        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            // A code works once per 30 seconds. Tests sign the same user in faster than that.
            await Database.SqlAsync(Database.Owner, """UPDATE "MfaSettings" SET "LastUsedStep" = 0 WHERE "UserId" = @p1""", user.Id);
            response = await client.CompleteLoginAsync(await response.ChallengeAsync(), MfaCalls.Code(TestUser.MfaSecret));
        }

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    public async Task<HttpClient> SignInAsNewAsync(string role) => await SignInAsync(await CreateUserAsync(role));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SigningKey.Dispose();
        if (Directory.Exists(DocumentsDirectory))
        {
            Directory.Delete(DocumentsDirectory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Database", Database.App);
        builder.UseSetting("Database:Provider", Database.Provider.ToString());
        builder.UseSetting("Cors:AllowedOrigins:0", AllowedOrigin);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(SigningKey.ExportPkcs8PrivateKey()));
        builder.UseSetting("Mfa:EncryptionKey", MfaKey.EncryptionKey);
        builder.UseSetting("Documents:Directory", DocumentsDirectory);

        // All tests share one address. RateLimitTests lowers these again.
        builder.UseSetting("RateLimits:Credentials", "100000");
        builder.UseSetting("RateLimits:Session", "100000");
        builder.UseSetting("RateLimits:Everything", "100000");
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }
}
