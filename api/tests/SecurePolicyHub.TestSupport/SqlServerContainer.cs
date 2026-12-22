using DotNet.Testcontainers.Builders;
using Microsoft.Data.SqlClient;
using SecurePolicyHub.Infrastructure.Database;
using Testcontainers.MsSql;

namespace SecurePolicyHub.TestSupport;

/// <summary>One SQL Server container per test run, set up by the same role script as Compose.</summary>
internal static class SqlServerContainer
{
    private const string OwnerPassword = "owner-test-password";
    private const string AppPassword = "app-test-password";
    private static readonly Lazy<Task<MsSqlContainer>> Container = new(StartAsync);

    // The first run also creates the logins, so two at once would collide.
    private static readonly SemaphoreSlim OneAtATime = new(1);

    public static async Task<TestDatabase> CreateDatabaseAsync()
    {
        var container = await Container.Value;
        var name = $"test_{Guid.NewGuid():N}";
        await OneAtATime.WaitAsync();
        try
        {
            var result = await container.ExecAsync(
            [
                "/bin/bash", "-c",
                $"DATABASE={name} SQLCMDPASSWORD=\"$MSSQL_SA_PASSWORD\" /opt/mssql-tools18/bin/sqlcmd -C -b -U sa -i /roles.sql",
            ]);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"The role script failed: {result.Stdout} {result.Stderr}");
            }
        }
        finally
        {
            OneAtATime.Release();
        }

        return new TestDatabase(
            DatabaseProvider.SqlServer,
            Connection(container, name, "policyhub_owner", OwnerPassword),
            Connection(container, name, "policyhub_app", AppPassword));
    }

    private static string Connection(MsSqlContainer container, string database, string user, string password) =>
        new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = database, UserID = user, Password = password, MaxPoolSize = 200,
        }.ConnectionString;

    private static async Task<MsSqlContainer> StartAsync()
    {
        var container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .WithEnvironment("OWNER_DB_PASSWORD", OwnerPassword)
            .WithEnvironment("APP_DB_PASSWORD", AppPassword)
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "2048")
            .WithResourceMapping(new FileInfo(Path.Combine(AppContext.BaseDirectory, "sqlserver-roles.sql")), new FileInfo("/roles.sql"))
            .Build();
        await container.StartAsync();
        return container;
    }
}
