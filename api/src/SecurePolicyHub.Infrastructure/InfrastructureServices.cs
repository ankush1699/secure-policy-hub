using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SecurePolicyHub.Application;

namespace SecurePolicyHub.Infrastructure;

public static class InfrastructureServices
{
    public const string PostgresMigrationsAssembly = "SecurePolicyHub.Migrations.Postgres";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Configuration is read when the context is first built, not at startup, so tests can
        // replace it and the OpenAPI document can be generated without a database.
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Database")
                ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(PostgresMigrationsAssembly));
        });

        services.AddScoped<IDatabaseProbe, DatabaseProbe>();
        return services;
    }
}
