using System.Text;
using Demo.Data.Audit;
using Demo.Platform.Audit;

namespace Demo.IntegrationTests.Audit;

/// <summary>
/// Pins versions 1 and 2 of the chain encoding: every stored hash depends on these exact bytes, so a library upgrade or a
/// refactor that changes them would break every chain.
/// </summary>
public sealed class AuditChainEncodingTests
{
    private static readonly byte[] _key = [.. Enumerable.Range(0, 32).Select(value => (byte)value)];

    [Fact]
    public void Version_1_encodes_and_hashes_to_the_same_bytes_as_ever()
    {
        var entry = Entry();

        Encoding.UTF8.GetString(AuditChain.Canonical(entry)).ShouldBe(ExpectedCanonical);
        Convert.ToHexString(AuditChain.Hash(entry, _key)).ShouldBe(ExpectedHash);
    }

    [Fact]
    public void Version_2_adds_the_demo_session_after_the_support_session_and_hashes_to_the_same_bytes_as_ever()
    {
        var entry = Entry();
        entry.ChainVersion = 2;
        entry.DemoSessionId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");

        Encoding.UTF8.GetString(AuditChain.Canonical(entry)).ShouldBe(ExpectedCanonicalV2);
        Convert.ToHexString(AuditChain.Hash(entry, _key)).ShouldBe(ExpectedHashV2);
    }

    [Fact]
    public void Version_1_ignores_the_demo_session_so_older_entries_keep_their_hashes()
    {
        var entry = Entry();
        entry.DemoSessionId = Guid.NewGuid();

        Convert.ToHexString(AuditChain.Hash(entry, _key)).ShouldBe(ExpectedHash);
    }

    [Fact]
    public void A_local_time_hashes_as_the_utc_time_it_is_stored_as()
    {
        var utc = Entry();
        var local = Entry();
        local.OccurredAtUtc = utc.OccurredAtUtc.ToLocalTime();

        AuditChain.Hash(local, _key).ShouldBe(AuditChain.Hash(utc, _key));
    }

    private const string ExpectedCanonical = """
        ["audit-chain/v1","0a0b0c0d-0e0f-1011-1213-141516171819","11111111-2222-3333-4444-555555555555","42","2026-12-17T08:09:10.1234567","StaffMember","66666666-7777-8888-9999-aaaaaaaaaaaa","Zo\u00EB \u0022Chef\u0022 \u003CO\u0027Brien\u003E \uFFFD",null,null,"203.0.113.7","Mozilla/5.0 \u0026 co",null,"store.updated","Store","a/b","[{\u0022field\u0022:\u0022Name\u0022,\u0022before\u0022:\u0022Caf\u00E9\u0022,\u0022after\u0022:\u0022Caf\u00E9\\n2\u0022}]",null,"k1","ABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABAB"]
        """;

    private const string ExpectedHash = "8190AFCB1D9B8184AD184BB2774CA82581468B0C39FE7D6CC0C550F5B64B93B5";

    private const string ExpectedCanonicalV2 = """
        ["audit-chain/v2","0a0b0c0d-0e0f-1011-1213-141516171819","11111111-2222-3333-4444-555555555555","42","2026-12-17T08:09:10.1234567","StaffMember","66666666-7777-8888-9999-aaaaaaaaaaaa","Zo\u00EB \u0022Chef\u0022 \u003CO\u0027Brien\u003E \uFFFD",null,null,"bbbbbbbb-cccc-dddd-eeee-ffffffffffff","203.0.113.7","Mozilla/5.0 \u0026 co",null,"store.updated","Store","a/b","[{\u0022field\u0022:\u0022Name\u0022,\u0022before\u0022:\u0022Caf\u00E9\u0022,\u0022after\u0022:\u0022Caf\u00E9\\n2\u0022}]",null,"k1","ABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABABAB"]
        """;

    private const string ExpectedHashV2 = "D908FE8A4F4607FE69A3B2974DD5A05D1BCF55500CBFCD43C06656746A290E22";

    private static AuditLogEntry Entry() => new()
    {
        Id = Guid.Parse("0a0b0c0d-0e0f-1011-1213-141516171819"),
        TenantId = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        Seq = 42,
        OccurredAtUtc = new DateTime(2026, 12, 17, 8, 9, 10, DateTimeKind.Utc).AddTicks(1234567),
        ActorType = ActorType.StaffMember,
        ActorId = Guid.Parse("66666666-7777-8888-9999-aaaaaaaaaaaa"),
        ActorName = "Zoë \"Chef\" <O'Brien> \ud800",
        UserId = null,
        SupportSessionId = null,
        IpAddress = "203.0.113.7",
        UserAgent = "Mozilla/5.0 & co",
        TraceId = null,
        Action = "store.updated",
        EntityType = "Store",
        EntityKey = "a/b",
        Changes = "[{\"field\":\"Name\",\"before\":\"Café\",\"after\":\"Café\\n2\"}]",
        Reason = null,
        KeyId = "k1",
        ChainVersion = 1,
        PrevHash = [.. Enumerable.Repeat((byte)0xAB, 32)],
    };
}
