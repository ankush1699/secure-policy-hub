using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace SecurePolicyHub.Infrastructure.Database;

public enum DatabaseProvider
{
    Postgres,
    SqlServer,
}

/// <summary>The one place that knows which database products exist.</summary>
public static class DatabaseSelection
{
    public static DatabaseProvider Provider(this IConfiguration configuration) =>
        configuration.GetValue("Database:Provider", DatabaseProvider.Postgres);

    public static DbContextOptionsBuilder UseDatabase(
        this DbContextOptionsBuilder options, DatabaseProvider provider, string connectionString) => provider switch
    {
        DatabaseProvider.Postgres => options.UseNpgsql(
            connectionString, npgsql => npgsql.MigrationsAssembly("SecurePolicyHub.Migrations.Postgres")),
        DatabaseProvider.SqlServer => options.UseSqlServer(
            connectionString, sqlServer => sqlServer.MigrationsAssembly("SecurePolicyHub.Migrations.SqlServer")),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };
}
