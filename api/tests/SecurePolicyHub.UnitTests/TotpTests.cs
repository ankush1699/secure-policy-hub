using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.UnitTests;

public class TotpTests
{
    private static readonly byte[] Secret = "12345678901234567890"u8.ToArray();

    /// <summary>The examples from RFC 6238, appendix B, shortened to six digits.</summary>
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    [InlineData(20000000000, "353130")]
    public void Matches_the_standard(long seconds, string code) =>
        Assert.Equal(code, Totp.CodeFor(Secret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(seconds))));

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Allows_one_step_of_clock_difference(int offset, bool accepted)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1111111111);
        var step = Totp.StepAt(now) + offset;

        Assert.Equal(accepted ? step : null, Totp.FindStep(Secret, Totp.CodeFor(Secret, step), now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("28708")]
    [InlineData("not a code")]
    public void Refuses_anything_else(string code) =>
        Assert.Null(Totp.FindStep(Secret, code, DateTimeOffset.FromUnixTimeSeconds(59)));

    /// <summary>RFC 4648 examples, without the padding that authenticator apps do not expect.</summary>
    [Theory]
    [InlineData("f", "MY")]
    [InlineData("foob", "MZXW6YQ")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void Writes_base32(string text, string expected) =>
        Assert.Equal(expected, Totp.ToBase32(System.Text.Encoding.ASCII.GetBytes(text)));
}
