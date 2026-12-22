using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.TestSupport;

/// <summary>
/// A new, empty database on the product named by the TEST_DATABASE environment variable:
/// Postgres (the default) or SqlServer.
/// </summary>
public sealed record TestDatabase(DatabaseProvider Provider, string Owner, string App)
{
    public static DatabaseProvider Selected { get; } =
        Enum.Parse<DatabaseProvider>(Environment.GetEnvironmentVariable("TEST_DATABASE") is { Length: > 0 } name ? name : "Postgres");

    public static Task<TestDatabase> CreateAsync() => Selected switch
    {
        DatabaseProvider.SqlServer => SqlServerContainer.CreateDatabaseAsync(),
        _ => PostgresContainer.CreateDatabaseAsync(),
    };

    /// <summary>A context that connects as the owner and is therefore not limited by row security.</summary>
    public AppDbContext CreateOwnerContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        options.UseDatabase(Provider, Owner);
        return new AppDbContext(options.Options);
    }

    /// <summary>Runs SQL directly, outside the API. Parameters are named @p1, @p2 and so on.</summary>
    public async Task<object?> SqlAsync(string connectionString, string sql, params object[] parameters)
    {
        await using DbConnection connection = Provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connectionString)
            : new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (index, value) in parameters.Index())
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = $"@p{index + 1}";
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return await command.ExecuteScalarAsync();
    }
}
