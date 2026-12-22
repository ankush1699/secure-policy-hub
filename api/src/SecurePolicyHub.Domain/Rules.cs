namespace SecurePolicyHub.Domain;

internal static class Rules
{
    public static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new RuleViolationException(message);
        }
    }

    public static bool HasCents(decimal amount) => decimal.Round(amount, 2) == amount;
}
