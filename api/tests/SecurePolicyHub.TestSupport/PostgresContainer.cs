using Npgsql;
using SecurePolicyHub.Infrastructure.Database;
using Testcontainers.PostgreSql;

namespace SecurePolicyHub.TestSupport;

/// <summary>One PostgreSQL container per test run, set up by the same role script as Compose. Each test class gets its own database.</summary>
internal static class PostgresContainer
{
    private const string OwnerPassword = "owner-test-password";
    private const string AppPassword = "app-test-password";
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(StartAsync);

    public static async Task<TestDatabase> CreateDatabaseAsync()
    {
        var container = await Container.Value;
        var name = $"test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(Connection(container, "postgres")))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();

            // A copy keeps the schema permissions from the role script, but not the ones on the database itself.
            command.CommandText = $"CREATE DATABASE {name} TEMPLATE policyhub_template";
            await command.ExecuteNonQueryAsync();
            command.CommandText = $"REVOKE ALL ON DATABASE {name} FROM PUBLIC; GRANT CONNECT ON DATABASE {name} TO policyhub_owner, policyhub_app";
            await command.ExecuteNonQueryAsync();
        }

        return new TestDatabase(
            DatabaseProvider.Postgres,
            Connection(container, name, "policyhub_owner", OwnerPassword),
            Connection(container, name, "policyhub_app", AppPassword));
    }

    private static string Connection(PostgreSqlContainer container, string database, string? user = null, string? password = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = database,
            IncludeErrorDetail = true,
        };
        if (user is not null)
        {
            builder.Username = user;
            builder.Password = password;
        }

        return builder.ConnectionString;
    }

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        var roleScript = Path.Combine(AppContext.BaseDirectory, "postgres-roles.sh");
        var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("policyhub_template")
            .WithEnvironment("OWNER_DB_PASSWORD", OwnerPassword)
            .WithEnvironment("APP_DB_PASSWORD", AppPassword)
            .WithResourceMapping(new FileInfo(roleScript), new FileInfo("/docker-entrypoint-initdb.d/roles.sh"))
            .WithCommand("-c", "max_connections=300")
            .Build();
        await container.StartAsync();
        return container;
    }
}
