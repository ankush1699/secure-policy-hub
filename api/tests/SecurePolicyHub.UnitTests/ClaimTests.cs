using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;

namespace SecurePolicyHub.UnitTests;

public class ClaimTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    [Theory]
    [InlineData("10000", false)]
    [InlineData("10000.01", true)]
    public void The_limit_decides_how_many_approvals_are_needed(string amount, bool two)
    {
        var claim = InReview(decimal.Parse(amount));

        claim.Approve(First, Now);

        Assert.Equal(two ? ClaimStatus.UnderReview : ClaimStatus.Approved, claim.Status);
    }

    [Fact]
    public void The_second_approval_must_come_from_someone_else()
    {
        var claim = InReview(20_000m);
        claim.Approve(First, Now);

        Assert.Throws<RuleViolationException>(() => claim.Approve(First, Now));
        claim.Approve(Second, Now);

        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal([First, Second], claim.Approvals.Select(approval => approval.AdjusterId));
    }

    [Fact]
    public void Only_the_reviewer_decides_first()
    {
        var claim = InReview(20_000m);

        Assert.Throws<RuleViolationException>(() => claim.Approve(Second, Now));
        Assert.Throws<RuleViolationException>(() => claim.Reject(Second, "No.", Now));
    }

    [Fact]
    public void The_second_person_can_also_reject()
    {
        var claim = InReview(20_000m);
        claim.Approve(First, Now);

        claim.Reject(Second, "The photos do not match.", Now);

        Assert.Equal(ClaimStatus.Rejected, claim.Status);
    }

    [Fact]
    public void A_rejection_needs_a_reason() =>
        Assert.Throws<RuleViolationException>(() => InReview(1m).Reject(First, " ", Now));

    [Fact]
    public void Steps_cannot_be_skipped_or_repeated()
    {
        var submitted = Submit(1m);
        Assert.Throws<RuleViolationException>(() => submitted.Approve(First, Now));
        Assert.Throws<RuleViolationException>(() => submitted.MarkPaid(First, Now));

        var review = InReview(1m);
        Assert.Throws<RuleViolationException>(() => review.StartReview(Second));
        review.Approve(First, Now);
        Assert.Throws<RuleViolationException>(() => review.Reject(Second, "Too late.", Now));
        Assert.Throws<RuleViolationException>(() => review.MarkPaid(Second, Now));
        review.MarkPaid(First, Now);
        Assert.Throws<RuleViolationException>(() => review.MarkPaid(First, Now));
        Assert.Throws<RuleViolationException>(() => review.AddDocument("a.pdf", "application/pdf", 1, "x", Now));
    }

    [Fact]
    public void A_claim_holds_a_limited_number_of_documents()
    {
        var claim = Submit(1m);
        for (var i = 0; i < Claim.MaxDocuments; i++)
        {
            claim.AddDocument("a.pdf", "application/pdf", 1, $"{i}", Now);
        }

        Assert.Throws<RuleViolationException>(() => claim.AddDocument("a.pdf", "application/pdf", 1, "x", Now));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public void Unreasonable_amounts_are_refused(string amount) =>
        Assert.Throws<RuleViolationException>(() => Submit(decimal.Parse(amount)));

    [Fact]
    public void The_incident_cannot_be_in_the_future() =>
        Assert.Throws<RuleViolationException>(() => Submit(1m, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(1)));

    private static Claim Submit(decimal amount, DateOnly? date = null) => Claim.Submit(
        "CLM-1", Guid.NewGuid(), Guid.NewGuid(), amount, date ?? new DateOnly(2026, 5, 1), "Broken window", "key-12345", [], Now);

    private static Claim InReview(decimal amount)
    {
        var claim = Submit(amount);
        claim.StartReview(First);
        return claim;
    }
}
