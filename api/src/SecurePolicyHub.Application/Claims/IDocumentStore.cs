namespace SecurePolicyHub.Application.Claims;

/// <summary>Keeps file contents. It picks the names itself and never sees the ones users chose.</summary>
public interface IDocumentStore
{
    Task<string> SaveAsync(byte[] content, CancellationToken cancellationToken);

    Stream? Open(string storageName);

    void Delete(string storageName);
}
