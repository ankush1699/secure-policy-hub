using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.UnitTests;

public class PolicyTests
{
    private static readonly DateOnly Today = new(2026, 6, 1);
    private static readonly PolicyTerms Terms = new(PolicyType.Home, 500m, 100_000m, Today, Today.AddYears(1));

    public static TheoryData<string, PolicyStatus, bool> Transitions()
    {
        var allowed = new Dictionary<string, PolicyStatus>
        {
            ["change"] = PolicyStatus.Draft,
            ["quote"] = PolicyStatus.Draft,
            ["activate"] = PolicyStatus.Quoted,
            ["cancel"] = PolicyStatus.Active,
        };
        var data = new TheoryData<string, PolicyStatus, bool>();
        foreach (var (action, from) in allowed)
        {
            foreach (var status in Enum.GetValues<PolicyStatus>())
            {
                data.Add(action, status, status == from);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Transitions))]
    public void Each_action_works_from_one_status_only(string action, PolicyStatus from, bool allowed)
    {
        var (policy, today) = PolicyIn(from);
        var version = policy.Version;
        Action act = action switch
        {
            "change" => () => policy.Change(Terms with { Premium = 600m }),
            "quote" => policy.Quote,
            "activate" => () => policy.Activate(today),
            _ => () => policy.Cancel(today),
        };

        if (allowed)
        {
            act();
            Assert.Equal(version + 1, policy.Version);
        }
        else
        {
            Assert.Throws<RuleViolationException>(act);
            Assert.Equal(version, policy.Version);
            Assert.Equal(from, policy.StatusOn(today));
        }
    }

    [Fact]
    public void An_active_policy_is_valid_on_its_last_day_and_expired_the_day_after()
    {
        var (policy, _) = PolicyIn(PolicyStatus.Active);

        Assert.Equal(PolicyStatus.Active, policy.StatusOn(Terms.EndDate));
        Assert.Equal(PolicyStatus.Expired, policy.StatusOn(Terms.EndDate.AddDays(1)));
    }

    [Fact]
    public void A_period_that_is_over_cannot_be_activated()
    {
        var (policy, _) = PolicyIn(PolicyStatus.Quoted);

        Assert.Throws<RuleViolationException>(() => policy.Activate(Terms.EndDate.AddDays(1)));
    }

    [Theory]
    [InlineData("0", "1000")]
    [InlineData("-5", "1000")]
    [InlineData("1000000.01", "1000")]
    [InlineData("10.005", "1000")]
    [InlineData("10", "0")]
    [InlineData("10", "100000000.01")]
    public void Unreasonable_amounts_are_refused(string premium, string coverage) =>
        Assert.Throws<RuleViolationException>(() => NewDraft(Terms with
        {
            Premium = decimal.Parse(premium), CoverageLimit = decimal.Parse(coverage),
        }));

    [Fact]
    public void A_period_must_end_after_it_starts() =>
        Assert.Throws<RuleViolationException>(() => NewDraft(Terms with { EndDate = Terms.StartDate }));

    [Fact]
    public void An_agent_cannot_look_after_their_own_policies()
    {
        var user = Guid.NewGuid();

        Assert.Throws<RuleViolationException>(() => Customer.For(user).AssignTo(user));
    }

    private static Policy NewDraft(PolicyTerms terms) => Policy.Draft("POL-1", Guid.NewGuid(), terms, DateTimeOffset.UnixEpoch);

    private static (Policy Policy, DateOnly Today) PolicyIn(PolicyStatus status)
    {
        var policy = NewDraft(Terms);
        if (status != PolicyStatus.Draft)
        {
            policy.Quote();
        }

        if (status is PolicyStatus.Active or PolicyStatus.Cancelled or PolicyStatus.Expired)
        {
            policy.Activate(Today);
        }

        if (status == PolicyStatus.Cancelled)
        {
            policy.Cancel(Today);
        }

        return (policy, status == PolicyStatus.Expired ? Terms.EndDate.AddDays(1) : Today);
    }
}
