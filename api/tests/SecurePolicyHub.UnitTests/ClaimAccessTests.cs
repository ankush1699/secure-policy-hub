using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using SecurePolicyHub.Api.Security;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;

namespace SecurePolicyHub.UnitTests;

/// <summary>The authorization handler alone, as if the query before it had returned the wrong record.</summary>
public class ClaimAccessTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Reviewer = Guid.NewGuid();
    private static readonly Guid Stranger = Guid.NewGuid();

    [Theory]
    [InlineData(Roles.Customer, "owner", ClaimStatus.UnderReview, true, true, false)]
    [InlineData(Roles.Customer, "stranger", ClaimStatus.Submitted, false, false, false)]
    [InlineData(Roles.Adjuster, "reviewer", ClaimStatus.UnderReview, true, false, true)]
    [InlineData(Roles.Adjuster, "stranger", ClaimStatus.Submitted, true, false, true)]
    [InlineData(Roles.Adjuster, "stranger", ClaimStatus.UnderReview, false, false, false)]
    [InlineData(Roles.Adjuster, "stranger", ClaimStatus.Paid, false, false, false)]
    [InlineData(Roles.Adjuster, "owner", ClaimStatus.Submitted, false, false, false)]
    [InlineData(Roles.Agent, "stranger", ClaimStatus.Submitted, false, false, false)]
    [InlineData(Roles.Admin, "stranger", ClaimStatus.Submitted, false, false, false)]
    public async Task Only_the_owner_contributes_and_only_involved_adjusters_decide(
        string role, string person, ClaimStatus status, bool mayView, bool mayContribute, bool mayDecide)
    {
        var userId = person switch { "owner" => Owner, "reviewer" => Reviewer, _ => Stranger };
        var user = new ClaimsPrincipal(new ClaimsIdentity([new("sub", userId.ToString()), new("role", role)], "test"));
        var claim = new ClaimDetails(
            Guid.NewGuid(), "CLM-1", Guid.NewGuid(), "POL-1", "Ann", "Text", default, 1, false, status,
            default, null, 1, [], [], Owner, status == ClaimStatus.Submitted ? null : Reviewer);

        Assert.Equal(mayView, await SucceedsAsync(ClaimAccess.View));
        Assert.Equal(mayContribute, await SucceedsAsync(ClaimAccess.Contribute));
        Assert.Equal(mayDecide, await SucceedsAsync(ClaimAccess.Decide));

        async Task<bool> SucceedsAsync(ClaimAccess access)
        {
            var context = new AuthorizationHandlerContext([access], user, claim);
            await new ClaimAccessHandler().HandleAsync(context);
            return context.HasSucceeded;
        }
    }
}
