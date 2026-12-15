using Demo.Platform.Identity;

namespace Demo.UnitTests.Identity;

public sealed class RecoveryCodesTests
{
    [Fact]
    public void A_hash_is_uppercase_hex_sha256_and_not_the_code()
    {
        var hash = RecoveryCodes.Hash("ABCDE-12345");

        hash.Length.ShouldBe(64);
        hash.ShouldMatch("^[0-9A-F]{64}$");
        hash.ShouldNotContain("ABCDE");
    }

    [Theory]
    [InlineData("abcde-12345")]
    [InlineData("  ABCDE-12345 ")]
    [InlineData("Abcde-12345\t")]
    public void A_code_matches_whatever_its_case_and_surrounding_spaces(string typed) =>
        RecoveryCodes.Matches(RecoveryCodes.Hash("ABCDE-12345"), typed).ShouldBeTrue();

    [Theory]
    [InlineData("ABCDE-12346")]
    [InlineData("ABCDE12345")]
    [InlineData("")]
    public void Another_code_does_not_match(string typed) =>
        RecoveryCodes.Matches(RecoveryCodes.Hash("ABCDE-12345"), typed).ShouldBeFalse();

    [Fact]
    public void A_stored_value_that_is_not_a_hash_never_matches() =>
        RecoveryCodes.Matches("ABCDE-12345", "ABCDE-12345").ShouldBeFalse();

    [Fact]
    public void New_codes_have_identity_shape_without_confusable_characters()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => RecoveryCodes.New()).ToList();

        codes.ShouldAllBe(code => System.Text.RegularExpressions.Regex.IsMatch(code, "^[23456789BCDFGHJKMNPQRTVWXY]{5}-[23456789BCDFGHJKMNPQRTVWXY]{5}$"));
        codes.Distinct().Count().ShouldBe(200);
    }
}
