using Microsoft.AspNetCore.Authorization;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.Api.Security;

/// <summary>What a caller wants to do with one particular policy.</summary>
internal sealed class PolicyAccess : IAuthorizationRequirement
{
    public static readonly PolicyAccess View = new();
    public static readonly PolicyAccess Manage = new();
}

/// <summary>
/// Compares the caller with the owner and the agent of a loaded policy. The query is already limited
/// to the caller's own policies. This second check does not depend on that query being right.
/// </summary>
internal sealed class PolicyAccessHandler : AuthorizationHandler<PolicyAccess, PolicyDetails>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PolicyAccess requirement, PolicyDetails policy)
    {
        var caller = context.User.ToCaller();
        var isAgent = caller.Role == Roles.Agent && policy.AgentUserId == caller.UserId;
        var isOwner = caller.Role == Roles.Customer && policy.OwnerUserId == caller.UserId
            && policy.Status != PolicyStatus.Draft;

        if (isAgent || (isOwner && requirement == PolicyAccess.View))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
