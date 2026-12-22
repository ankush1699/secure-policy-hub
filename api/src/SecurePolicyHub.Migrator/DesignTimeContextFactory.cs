using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SecurePolicyHub.Infrastructure;

namespace SecurePolicyHub.Migrator;

/// <summary>Used only by <c>dotnet ef migrations add</c>, which needs the model but no real database.</summary>
internal sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=unused", npgsql => npgsql.MigrationsAssembly(InfrastructureServices.PostgresMigrationsAssembly))
            .Options);
}
