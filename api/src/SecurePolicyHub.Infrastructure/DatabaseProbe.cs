using SecurePolicyHub.Application;

namespace SecurePolicyHub.Infrastructure;

internal sealed class DatabaseProbe(AppDbContext db) : IDatabaseProbe
{
    public Task<bool> CanConnectAsync(CancellationToken cancellationToken) =>
        db.Database.CanConnectAsync(cancellationToken);
}
