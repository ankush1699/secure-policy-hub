using System.Net;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Domain;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

/// <summary>Without an administrator nobody could ever manage the system again. The tests share a database, so they clean up.</summary>
public class LastAdminTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Admins_who_demote_each_other_in_parallel_leave_one_admin()
    {
        for (var round = 0; round < 5; round++)
        {
            var (first, second) = await TwoAdminsAsync();

            var responses = await Task.WhenAll(DemoteAsync(first.Client, second.User), DemoteAsync(second.Client, first.User));

            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(responses, response =>
                response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity);
            Assert.Equal(1L, await AdminCountAsync());
        }
    }

    [Fact]
    public async Task A_demoted_admin_cannot_use_their_remaining_minutes_to_remove_the_last_one()
    {
        var (first, second) = await TwoAdminsAsync();

        var demoted = await DemoteAsync(first.Client, second.User);
        var revenge = await DemoteAsync(second.Client, first.User);

        Assert.Equal(HttpStatusCode.NoContent, demoted.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, revenge.StatusCode);
        Assert.Equal(1L, await AdminCountAsync());
    }

    private static Task<HttpResponseMessage> DemoteAsync(HttpClient client, TestUser user) =>
        client.PutJsonAsync($"/api/v1/admin/users/{user.Id}/role", new ChangeRoleRequest(Roles.Adjuster));

    private async Task<((HttpClient Client, TestUser User) First, (HttpClient Client, TestUser User) Second)> TwoAdminsAsync()
    {
        await ApiFactory.SqlAsync(api.OwnerConnectionString, """
            DELETE FROM "UserRoles" WHERE "RoleId" = (SELECT "Id" FROM "Roles" WHERE "Name" = 'Admin')
            """);
        var first = await api.CreateUserAsync(Roles.Admin);
        var second = await api.CreateUserAsync(Roles.Admin);
        return ((await api.SignInAsync(first), first), (await api.SignInAsync(second), second));
    }

    private Task<object?> AdminCountAsync() => ApiFactory.SqlAsync(api.OwnerConnectionString, """
        SELECT count(*) FROM "UserRoles" ur JOIN "Roles" r ON r."Id" = ur."RoleId" WHERE r."Name" = 'Admin'
        """);
}
