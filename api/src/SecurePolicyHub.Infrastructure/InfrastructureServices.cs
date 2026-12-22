using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Infrastructure.Claims;
using SecurePolicyHub.Infrastructure.Identity;
using SecurePolicyHub.Infrastructure.Policies;

namespace SecurePolicyHub.Infrastructure;

public static class InfrastructureServices
{
    public const string PostgresMigrationsAssembly = "SecurePolicyHub.Migrations.Postgres";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Configuration is read when a service is first built, not at startup, so tests can
        // replace it and the OpenAPI document can be generated without a database.
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Database")
                ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(PostgresMigrationsAssembly));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IDatabaseProbe, DatabaseProbe>();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Length beats forced symbols, which push people towards "Password1!".
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 5;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>();

        // OWASP's minimum for PBKDF2 with SHA-512. The framework default is 100,000.
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);

        services.AddSingleton(provider =>
            provider.GetRequiredService<IConfiguration>().GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings());
        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton<AccessTokenIssuer>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserAdministration, UserAdministration>();
        services.AddScoped<ICustomerAdministration, CustomerAdministration>();
        services.AddScoped<IPolicyService, PolicyService>();
        services.AddScoped<IClaimService, ClaimService>();
        services.AddSingleton<IDocumentStore, FileDocumentStore>();
        return services;
    }
}
