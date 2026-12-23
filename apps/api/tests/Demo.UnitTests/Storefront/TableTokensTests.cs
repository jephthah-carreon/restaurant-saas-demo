using Demo.Features.Storefront;
using Demo.Platform.Security;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Configuration;

namespace Demo.UnitTests.Storefront;

/// <summary>The signed links of table QR codes (D10.3 (8)).</summary>
public sealed class TableTokensTests
{
    private readonly StoreTable _table = new() { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), StoreId = Guid.NewGuid(), Name = "12" };

    [Fact]
    public void A_table_gets_the_same_short_token_each_time_and_the_token_leads_back_to_it()
    {
        var tokens = Tokens("k1");
        var token = tokens.For(_table);

        tokens.For(_table).ShouldBe(token);
        token.ShouldMatch(@"^k1\.[A-Za-z0-9_-]{43}$");
        TableTokens.TableIdOf(token).ShouldBe(_table.Id);
        tokens.IsFor(token, _table).ShouldBeTrue();
    }

    [Fact]
    public void A_replaced_code_ends_the_old_token()
    {
        var tokens = Tokens("k1");
        var old = tokens.For(_table);

        _table.ReplaceCode();

        tokens.For(_table).ShouldNotBe(old);
        tokens.IsFor(old, _table).ShouldBeFalse();
    }

    [Fact]
    public void A_token_fits_only_its_own_table_store_and_restaurant()
    {
        var tokens = Tokens("k1");
        var token = tokens.For(_table);

        tokens.IsFor(token, new() { Id = Guid.NewGuid(), TenantId = _table.TenantId, StoreId = _table.StoreId, Name = "12" }).ShouldBeFalse();
        tokens.IsFor(token, new() { Id = _table.Id, TenantId = _table.TenantId, StoreId = Guid.NewGuid(), Name = "12" }).ShouldBeFalse();
        tokens.IsFor(token, new() { Id = _table.Id, TenantId = Guid.NewGuid(), StoreId = _table.StoreId, Name = "12" }).ShouldBeFalse();
    }

    [Fact]
    public void Printed_codes_outlive_a_new_key_until_the_old_one_is_removed()
    {
        var token = Tokens("k1").For(_table);

        Tokens("k2").IsFor(token, _table).ShouldBeTrue();
        Tokens("k2", keepFirst: false).IsFor(token, _table).ShouldBeFalse();
    }

    [Theory]
    [InlineData("table_2027")]
    [InlineData("a-key-id-of-21-letters")]
    public void A_key_id_that_no_scan_could_read_signs_nothing(string keyId) =>
        Should.Throw<SigningKeyMissingException>(() => Tokens(keyId).For(_table)).Message.ShouldContain(keyId);

    [Fact]
    public void A_changed_token_is_refused()
    {
        var tokens = Tokens("k1");
        var token = tokens.For(_table);

        for (var place = 0; place < token.Length; place++)
        {
            var changed = token[..place] + (token[place] == 'A' ? 'B' : 'A') + token[(place + 1)..];
            tokens.IsFor(changed, _table).ShouldBeFalse(changed);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("k1")]
    [InlineData("k1.")]
    [InlineData("k1.abc")]
    [InlineData("k1.!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    [InlineData("a:b.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Anything_else_is_no_token(string text)
    {
        TableTokens.TableIdOf(text).ShouldBeNull();
        Tokens("k1").IsFor(text, _table).ShouldBeFalse();
    }

    private static TableTokens Tokens(string current, bool keepFirst = true) => new(new ConfiguredSigningKeys(new ConfigurationBuilder()
        .AddInMemoryCollection([new($"SigningKeys:TableLinks:Keys:{current}", Convert.ToBase64String([.. Enumerable.Repeat((byte)3, 32)]))])
        .AddInMemoryCollection(
        [
            new("SigningKeys:TableLinks:CurrentKeyId", current),
            new("SigningKeys:TableLinks:Keys:k1", keepFirst ? Convert.ToBase64String([.. Enumerable.Repeat((byte)1, 32)]) : null),
            new("SigningKeys:TableLinks:Keys:k2", Convert.ToBase64String([.. Enumerable.Repeat((byte)2, 32)])),
        ])
        .Build()));
}
