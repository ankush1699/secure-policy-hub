namespace SecurePolicyHub.Domain;

/// <summary>A business rule was broken. The message is safe to show to the caller.</summary>
public sealed class RuleViolationException(string message) : Exception(message);
