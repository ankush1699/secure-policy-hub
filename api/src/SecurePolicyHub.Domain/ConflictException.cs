namespace SecurePolicyHub.Domain;

/// <summary>The record changed since the caller read it, so their change would overwrite someone else's.</summary>
public sealed class ConflictException(string message) : Exception(message)
{
    public ConflictException()
        : this("Someone else changed this record. Reload it and try again.")
    {
    }
}
