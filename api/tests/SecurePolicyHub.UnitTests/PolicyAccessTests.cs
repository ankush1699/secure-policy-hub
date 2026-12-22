using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.UnitTests;

/// <summary>The authorization handler alone, as if the query before it had returned the wrong record.</summary>
public class PolicyAccessTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Agent = Guid.NewGuid();
    private static readonly Guid Stranger = Guid.NewGuid();

    [Theory]
    [InlineData(Roles.Customer, "owner", PolicyStatus.Active, true, false)]
    [InlineData(Roles.Customer, "owner", PolicyStatus.Draft, false, false)]
    [InlineData(Roles.Customer, "stranger", PolicyStatus.Active, false, false)]
    [InlineData(Roles.Agent, "agent", PolicyStatus.Draft, true, true)]
    [InlineData(Roles.Agent, "stranger", PolicyStatus.Active, false, false)]
    [InlineData(Roles.Agent, "owner", PolicyStatus.Active, false, false)]
    [InlineData(Roles.Customer, "agent", PolicyStatus.Active, false, false)]
    [InlineData(Roles.Adjuster, "stranger", PolicyStatus.Active, false, false)]
    [InlineData(Roles.Admin, "stranger", PolicyStatus.Active, false, false)]
    public async Task Only_the_owner_may_view_and_only_the_agent_may_manage(
        string role, string person, PolicyStatus status, bool mayView, bool mayManage)
    {
        var userId = person switch { "owner" => Owner, "agent" => Agent, _ => Stranger };
        var user = new ClaimsPrincipal(new ClaimsIdentity([new("sub", userId.ToString()), new("role", role)], "test"));
        var policy = new PolicyDetails(
            Guid.NewGuid(), "POL-1", new CustomerSummary(Guid.NewGuid(), "Ann"), status,
            new PolicyTerms(PolicyType.Home, 1, 1, default, default), 1, 1, Owner, Agent);

        Assert.Equal(mayView, await SucceedsAsync(PolicyAccess.View));
        Assert.Equal(mayManage, await SucceedsAsync(PolicyAccess.Manage));

        async Task<bool> SucceedsAsync(PolicyAccess access)
        {
            var context = new AuthorizationHandlerContext([access], user, policy);
            await new PolicyAccessHandler().HandleAsync(context);
            return context.HasSucceeded;
        }
    }
}
