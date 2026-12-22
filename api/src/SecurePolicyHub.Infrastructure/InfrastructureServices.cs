using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Application.Auditing;
using SecurePolicyHub.Application.Auth;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Application.Reports;
using SecurePolicyHub.Infrastructure.Auditing;
using SecurePolicyHub.Infrastructure.Claims;
using SecurePolicyHub.Infrastructure.Database;
using SecurePolicyHub.Infrastructure.Identity;
using SecurePolicyHub.Infrastructure.Policies;
using SecurePolicyHub.Infrastructure.Reports;

namespace SecurePolicyHub.Infrastructure;

public static class InfrastructureServices
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Configuration is read when a service is first built, not at startup, so tests can
        // replace it and the OpenAPI document can be generated without a database.
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Database")
                ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

            options.UseDatabase(configuration.Provider(), connectionString);
            if (configuration.Provider() == DatabaseProvider.Postgres)
            {
                options.AddInterceptors(new RowSecurityInterceptor(provider.GetRequiredService<IRequestContext>()));
            }
        });

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRequestContext, NoRequest>();
        services.AddScoped<AuditLog>();
        services.AddScoped<IAuditLog>(provider => provider.GetRequiredService<AuditLog>());
        services.AddScoped<IClaimsReport, ClaimsReport>();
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
        services.AddSingleton<MfaChallenges>();
        services.AddSingleton(provider =>
            provider.GetRequiredService<IConfiguration>().GetSection("Mfa").Get<MfaOptions>() ?? new MfaOptions());
        services.AddSingleton<MfaSecretProtector>();
        services.AddScoped<PasswordCheck>();
        services.AddScoped<MfaService>();
        services.AddScoped<IMfaService>(provider => provider.GetRequiredService<MfaService>());
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserAdministration, UserAdministration>();
        services.AddScoped<ICustomerAdministration, CustomerAdministration>();
        services.AddScoped<IPolicyService, PolicyService>();
        services.AddScoped<IClaimService, ClaimService>();
        services.AddSingleton<IDocumentStore, FileDocumentStore>();
        return services;
    }

    private sealed class NoRequest : IRequestContext
    {
        public Caller? Caller => null;

        public string? CorrelationId => null;
    }
}
