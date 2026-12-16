namespace Demo.IntegrationTests.Sql;

/// <summary>Fixed signing keys for the test hosts, as the containers get them from the environment.</summary>
internal static class TestSigningKeys
{
    public const string AuditChainKeyId = "test-1";

    public static readonly byte[] AuditChainKey = [.. Enumerable.Range(1, 32).Select(value => (byte)value)];

    public static IEnumerable<KeyValuePair<string, string?>> Settings =>
    [
        new("SigningKeys:AuditChain:CurrentKeyId", AuditChainKeyId),
        new($"SigningKeys:AuditChain:Keys:{AuditChainKeyId}", Convert.ToBase64String(AuditChainKey)),
    ];
}
