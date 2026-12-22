using static SecurePolicyHub.Domain.Rules;

namespace SecurePolicyHub.Domain.Policies;

public enum PolicyType
{
    Home,
    Auto,
    Travel,
    Liability,
}

public enum PolicyStatus
{
    Draft,
    Quoted,
    Active,
    Cancelled,

    /// <summary>Never stored. An active policy counts as expired once its end date has passed.</summary>
    Expired,
}

/// <summary>What an agent fills in.</summary>
public sealed record PolicyTerms(PolicyType Type, decimal Premium, decimal CoverageLimit, DateOnly StartDate, DateOnly EndDate);

/// <summary>Draft → Quoted → Active → Cancelled or Expired. The setters are private, so these methods are the only way to change it.</summary>
public sealed class Policy
{
    public const decimal MaxPremium = 1_000_000m;
    public const decimal MaxCoverage = 100_000_000m;

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public string Number { get; private init; } = "";
    public Guid CustomerId { get; private init; }
    public PolicyType Type { get; private set; }
    public PolicyStatus Status { get; private set; } = PolicyStatus.Draft;
    public decimal Premium { get; private set; }
    public decimal CoverageLimit { get; private set; }

    /// <summary>Sum of all claims that were not rejected. Changed only by the claim service, in single atomic updates.</summary>
    public decimal ClaimedAmount { get; private init; }

    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public DateTimeOffset CreatedAt { get; private init; }

    /// <summary>Goes up with every change. Callers send back the version they saw, which exposes lost updates.</summary>
    public int Version { get; private set; } = 1;

    public static Policy Draft(string number, Guid customerId, PolicyTerms terms, DateTimeOffset now)
    {
        var policy = new Policy { Number = number, CustomerId = customerId, CreatedAt = now };
        policy.Apply(terms);
        return policy;
    }

    public PolicyStatus StatusOn(DateOnly today) =>
        Status == PolicyStatus.Active && EndDate < today ? PolicyStatus.Expired : Status;

    /// <summary>The reason to show when a claim could not be booked on this policy.</summary>
    public string WhyNotCovered(decimal amount, DateOnly incidentDate)
    {
        if (Status != PolicyStatus.Active)
        {
            return "Claims are possible only on a policy that is or was active.";
        }

        return incidentDate < StartDate || incidentDate > EndDate
            ? "The incident is outside the policy period."
            : $"The amount is above the remaining coverage of {CoverageLimit - ClaimedAmount:0.00}.";
    }

    public void Change(PolicyTerms terms)
    {
        Require(Status == PolicyStatus.Draft, "Only a draft can be changed.");
        Apply(terms);
        Version++;
    }

    public void Quote()
    {
        Require(Status == PolicyStatus.Draft, "Only a draft can be quoted.");
        MoveTo(PolicyStatus.Quoted);
    }

    public void Activate(DateOnly today)
    {
        Require(Status == PolicyStatus.Quoted, "Only a quoted policy can be activated.");
        Require(EndDate >= today, "The policy period is already over.");
        MoveTo(PolicyStatus.Active);
    }

    public void Cancel(DateOnly today)
    {
        Require(StatusOn(today) == PolicyStatus.Active, "Only an active policy can be cancelled.");
        MoveTo(PolicyStatus.Cancelled);
    }

    private void Apply(PolicyTerms terms)
    {
        Require(terms.Premium is > 0 and <= MaxPremium, "The premium must be above 0 and at most 1,000,000.");
        Require(terms.CoverageLimit is > 0 and <= MaxCoverage, "The coverage must be above 0 and at most 100,000,000.");
        Require(HasCents(terms.Premium) && HasCents(terms.CoverageLimit), "Amounts can have at most two decimals.");
        Require(terms.EndDate > terms.StartDate, "The end date must be after the start date.");

        Type = terms.Type;
        Premium = terms.Premium;
        CoverageLimit = terms.CoverageLimit;
        StartDate = terms.StartDate;
        EndDate = terms.EndDate;
    }

    private void MoveTo(PolicyStatus status)
    {
        Status = status;
        Version++;
    }
}
