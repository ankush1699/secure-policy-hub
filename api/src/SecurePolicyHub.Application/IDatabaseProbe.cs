namespace SecurePolicyHub.Application;

/// <summary>Answers one question: can the application reach its database right now?</summary>
public interface IDatabaseProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
