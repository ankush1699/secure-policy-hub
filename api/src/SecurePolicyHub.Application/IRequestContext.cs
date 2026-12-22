namespace SecurePolicyHub.Application;

/// <summary>What the outer layer knows about the current request. Outside a request everything is null.</summary>
public interface IRequestContext
{
    Caller? Caller { get; }

    string? CorrelationId { get; }
}
