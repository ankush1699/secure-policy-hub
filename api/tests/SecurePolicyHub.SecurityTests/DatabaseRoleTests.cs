using Npgsql;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>What an attacker who controls the API's database connection still cannot do.</summary>
public class DatabaseRoleTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("""DROP TABLE "Users" """)]
    [InlineData("""ALTER TABLE "Users" ADD COLUMN x int""")]
    [InlineData("CREATE TABLE mine (id int)")]
    [InlineData("""DELETE FROM "Users" """)]
    [InlineData("""INSERT INTO "Roles" ("Id", "Name") VALUES (gen_random_uuid(), 'Root')""")]
    [InlineData("""DELETE FROM "__EFMigrationsHistory" """)]
    [InlineData("SET ROLE policyhub_owner")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    public async Task The_api_role_is_refused(string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => ApiFactory.SqlAsync(api.AppConnectionString, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }
}
