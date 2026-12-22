using Microsoft.Extensions.Configuration;
using SecurePolicyHub.Application.Claims;

namespace SecurePolicyHub.Infrastructure.Claims;

/// <summary>Stores documents in one directory that no web server publishes.</summary>
internal sealed class FileDocumentStore(IConfiguration configuration) : IDocumentStore
{
    private readonly string _directory = configuration["Documents:Directory"]
        ?? throw new InvalidOperationException("Documents:Directory is not configured.");

    public async Task<string> SaveAsync(byte[] content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_directory);
        var name = Guid.NewGuid().ToString("N");
        await using var file = new FileStream(PathOf(name), FileMode.CreateNew, FileAccess.Write);
        await file.WriteAsync(content, cancellationToken);
        return name;
    }

    public Stream? Open(string storageName) =>
        File.Exists(PathOf(storageName)) ? File.OpenRead(PathOf(storageName)) : null;

    public void Delete(string storageName) => File.Delete(PathOf(storageName));

    private string PathOf(string storageName) => Guid.TryParseExact(storageName, "N", out _)
        ? Path.Combine(_directory, storageName)
        : throw new ArgumentException("Not a name from this store.", nameof(storageName));
}
