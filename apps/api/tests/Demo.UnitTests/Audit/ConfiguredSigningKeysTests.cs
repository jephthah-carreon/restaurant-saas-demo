using Demo.Platform.Security;
using Microsoft.Extensions.Configuration;

namespace Demo.UnitTests.Audit;

public sealed class ConfiguredSigningKeysTests
{
    private static readonly string _key = Convert.ToBase64String(new byte[32]);

    [Fact]
    public void The_current_key_is_the_one_named_and_older_keys_stay_findable()
    {
        var keys = Keys(("CurrentKeyId", "k2"), ("Keys:k1", _key), ("Keys:k2", Convert.ToBase64String(new byte[40])));

        keys.Current(SigningKeyPurposes.AuditChain).Id.ShouldBe("k2");
        keys.Find(SigningKeyPurposes.AuditChain, "k1").ShouldNotBeNull().Secret.Length.ShouldBe(32);
        keys.Find(SigningKeyPurposes.AuditChain, "k3").ShouldBeNull();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("k1", null)]
    [InlineData("k1", "AAAA")]
    [InlineData("k1", "not base64!")]
    public void Without_a_usable_current_key_nothing_can_be_signed(string? currentKeyId, string? encoded)
    {
        var keys = Keys(("CurrentKeyId", currentKeyId), ("Keys:k1", encoded));

        Should.Throw<SigningKeyMissingException>(() => keys.Current(SigningKeyPurposes.AuditChain));
    }

    private static ConfiguredSigningKeys Keys(params (string Key, string? Value)[] settings) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(settings.Select(setting =>
            new KeyValuePair<string, string?>($"SigningKeys:{SigningKeyPurposes.AuditChain}:{setting.Key}", setting.Value)))
        .Build());
}
