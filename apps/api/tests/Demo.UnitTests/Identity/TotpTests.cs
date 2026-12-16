using System.Text;
using Demo.Platform.Identity;

namespace Demo.UnitTests.Identity;

/// <summary>RFC 6238 time-based codes, checked against the RFC's own SHA-1 test vectors (Appendix B).</summary>
public sealed class TotpTests
{
    private const string RfcKeyBase32 = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private static readonly byte[] _rfcKey = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, 287082)]
    [InlineData(1111111109L, 081804)]
    [InlineData(1111111111L, 050471)]
    [InlineData(1234567890L, 005924)]
    [InlineData(2000000000L, 279037)]
    [InlineData(20000000000L, 353130)]
    public void Computes_the_rfc_6238_codes(long unixSeconds, int code) =>
        Totp.Compute(_rfcKey, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))).ShouldBe(code);

    [Fact]
    public void A_step_is_thirty_seconds() =>
        (Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(60)), Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(89)))
            .ShouldBe((2L, 2L));

    [Theory]
    [InlineData(RfcKeyBase32)]
    [InlineData("gezdgnbvgy3tqojqgezdgnbvgy3tqojq")]
    [InlineData("GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ")]
    public void Decodes_base32_keys_in_any_case_with_or_without_spaces(string key) =>
        Totp.DecodeKey(key).ShouldBe(_rfcKey);

    [Theory]
    [InlineData("GEZDGNBV1")]
    [InlineData("GEZDGNBV=")]
    [InlineData("")]
    public void Refuses_keys_that_are_not_base32(string key) =>
        Should.Throw<FormatException>(() => Totp.DecodeKey(key));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Accepts_the_code_of_the_current_step_and_one_either_side(int offset)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now) + offset;

        Totp.MatchStep(_rfcKey, Format(Totp.Compute(_rfcKey, step)), now, lastStep: null).ShouldBe(step);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void Refuses_the_code_of_a_step_further_away(int offset)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);

        Totp.MatchStep(_rfcKey, Format(Totp.Compute(_rfcKey, Totp.StepAt(now) + offset)), now, lastStep: null).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Refuses_a_code_whose_step_was_already_used_or_passed(int lastStepAhead)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);

        Totp.MatchStep(_rfcKey, Format(Totp.Compute(_rfcKey, step)), now, lastStep: step + lastStepAhead).ShouldBeNull();
    }

    [Fact]
    public void Accepts_a_code_of_a_later_step_than_the_last_used()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);

        Totp.MatchStep(_rfcKey, Format(Totp.Compute(_rfcKey, step)), now, lastStep: step - 1).ShouldBe(step);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData(" 005924")]
    [InlineData("005924 ")]
    [InlineData("00592a")]
    [InlineData("-05924")]
    [InlineData("+05924")]
    [InlineData("００５９２４")]
    [InlineData("")]
    public void Codes_are_exactly_six_ascii_digits(string code) =>
        Totp.MatchStep(_rfcKey, code, DateTimeOffset.FromUnixTimeSeconds(1234567890), lastStep: null).ShouldBeNull();

    [Fact]
    public void The_rfc_code_matches_when_given_as_six_digits() =>
        Totp.MatchStep(_rfcKey, "005924", DateTimeOffset.FromUnixTimeSeconds(1234567890), lastStep: null)
            .ShouldBe(Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(1234567890)));

    private static string Format(int code) => code.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
}
