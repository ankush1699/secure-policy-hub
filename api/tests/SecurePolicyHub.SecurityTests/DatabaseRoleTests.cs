using System.Data.Common;
using Npgsql;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>What an attacker who controls the API's database connection still cannot do.</summary>
public class DatabaseRoleTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("""DROP TABLE "Users" """)]
    [InlineData("""ALTER TABLE "Users" ADD x int""")]
    [InlineData("CREATE TABLE mine (id int)")]
    [InlineData("""DELETE FROM "Users" """)]
    [InlineData("""INSERT INTO "Roles" ("Id", "Name") VALUES ('00000000-0000-0000-0000-000000000009', 'Root')""")]
    [InlineData("""DELETE FROM "__EFMigrationsHistory" """)]
    public Task The_api_role_is_refused(string sql) => RefusedAsync(sql);

    [Theory]
    [InlineData("""UPDATE "AuditEvents" SET "Outcome" = 'Succeeded'""")]
    [InlineData("""DELETE FROM "AuditEvents" """)]
    [InlineData("""TRUNCATE TABLE "AuditEvents" """)]
    [InlineData("""UPDATE "ClaimApprovals" SET "Decision" = 'Approved'""")]
    [InlineData("""DELETE FROM "ClaimApprovals" """)]
    [InlineData("""DELETE FROM "ClaimDocuments" """)]
    public Task Evidence_cannot_be_changed_or_removed(string sql) => RefusedAsync(sql);

    [Theory]
    [Trait("Database", "Postgres")]
    [InlineData("SET ROLE policyhub_owner")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("""ALTER TABLE "Claims" DISABLE ROW LEVEL SECURITY""")]
    [InlineData("""DROP POLICY read_own_claims ON "Claims" """)]
    [InlineData("""DROP TRIGGER limit_changes ON "Claims" """)]
    [InlineData("""CREATE OR REPLACE FUNCTION app_user_has_role(wanted text) RETURNS boolean LANGUAGE sql AS 'SELECT true'""")]
    public Task Postgres_specific_ways_out_are_refused(string sql) => RefusedAsync(sql);

    private async Task RefusedAsync(string sql)
    {
        var error = await Assert.ThrowsAnyAsync<DbException>(() => api.Database.SqlAsync(api.Database.App, sql));

        if (error is PostgresException)
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
        else
        {
            Assert.Contains("permission", error.Message, StringComparison.Ordinal);
        }
    }
}
