namespace SecurePolicyHub.Application;

/// <summary>Who is asking. Built from the validated token, never from request data.</summary>
public sealed record Caller(Guid UserId, string Role);
