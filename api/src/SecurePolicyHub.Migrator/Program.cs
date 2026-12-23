using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Migrator;

// Runs once per release, before the API starts, with the database role that owns the tables.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure();
builder.Services.AddScoped<DatabaseSetup>();
builder.Services.AddScoped<DemoData>();

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
await scope.ServiceProvider.GetRequiredService<DatabaseSetup>().RunAsync(CancellationToken.None);
await scope.ServiceProvider.GetRequiredService<DemoData>().AddAsync(CancellationToken.None);
