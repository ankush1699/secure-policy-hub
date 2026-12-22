using SecurePolicyHub.Application.Auth;

namespace SecurePolicyHub.Application.Admin;

public interface IUserAdministration
{
    Task<PagedResult<UserProfile>> ListAsync(string? role, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Changes a user's role and ends their sessions. Returns false if there is no such user.</summary>
    Task<bool> ChangeRoleAsync(Guid actingUserId, Guid userId, string role, CancellationToken cancellationToken);
}
