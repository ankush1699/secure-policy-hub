namespace SecurePolicyHub.Domain;

/// <summary>Each user has exactly one role.</summary>
public static class Roles
{
    public const string Customer = "Customer";
    public const string Agent = "Agent";
    public const string Adjuster = "Adjuster";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Customer, Agent, Adjuster, Admin];
}
