using Microsoft.AspNetCore.Identity;

namespace SecurePolicyHub.Infrastructure.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    public required string FullName { get; set; }
}
