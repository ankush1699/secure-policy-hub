namespace SecurePolicyHub.Domain;

/// <summary>A person who can hold policies. The agent is the only employee who may work on them.</summary>
public sealed class Customer
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid UserId { get; private init; }
    public Guid? AgentId { get; private set; }

    public static Customer For(Guid userId) => new() { UserId = userId };

    public void AssignTo(Guid agentId)
    {
        if (agentId == UserId)
        {
            throw new RuleViolationException("An agent cannot look after their own policies.");
        }

        AgentId = agentId;
    }
}
