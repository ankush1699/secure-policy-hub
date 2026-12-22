using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.Migrator;

/// <summary>
/// Used only by <c>dotnet ef migrations add</c>, which needs the model but no real database.
/// Pass <c>-- SqlServer</c> at the end for a SQL Server migration.
/// </summary>
internal sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        options.UseDatabase(args is [var name, ..] ? Enum.Parse<DatabaseProvider>(name) : DatabaseProvider.Postgres, "Server=unused");
        return new AppDbContext(options.Options);
    }
}
