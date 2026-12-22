using Microsoft.AspNetCore.Authorization;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;

namespace SecurePolicyHub.Api.Security;

/// <summary>What a caller wants to do with one particular claim.</summary>
internal sealed class ClaimAccess : IAuthorizationRequirement
{
    public static readonly ClaimAccess View = new();

    /// <summary>Add documents.</summary>
    public static readonly ClaimAccess Contribute = new();

    /// <summary>Review, approve, reject or pay. The domain rules then decide whether the step is possible.</summary>
    public static readonly ClaimAccess Decide = new();
}

/// <summary>Checks the loaded claim again, without relying on the query that found it.</summary>
internal sealed class ClaimAccessHandler : AuthorizationHandler<ClaimAccess, ClaimDetails>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ClaimAccess requirement, ClaimDetails claim)
    {
        var caller = context.User.ToCaller();
        var allowed = caller.Role switch
        {
            Roles.Customer => claim.OwnerUserId == caller.UserId && requirement != ClaimAccess.Decide,
            Roles.Adjuster => claim.OwnerUserId != caller.UserId && requirement != ClaimAccess.Contribute && IsInvolved(caller, claim),
            _ => false,
        };
        if (allowed)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static bool IsInvolved(Caller caller, ClaimDetails claim) =>
        claim.Status == ClaimStatus.Submitted
        || claim.AdjusterId == caller.UserId
        || claim.Decisions.Any(decision => decision.AdjusterId == caller.UserId)
        || (claim.Status == ClaimStatus.UnderReview && claim.Decisions.Count > 0);
}
