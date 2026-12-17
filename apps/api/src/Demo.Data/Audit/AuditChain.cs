using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Demo.Platform.Audit;

namespace Demo.Data.Audit;

/// <summary>
/// The tamper-evidence chain (D5.3, D1.2n layer 3): each entry's hash covers its fields and the previous entry's hash,
/// signed with a key kept outside the database, so a row changed, removed or forged with database access alone breaks
/// the chain at that row.
/// </summary>
internal static class AuditChain
{
    public const byte CurrentVersion = 2;

    public static readonly byte[] Genesis = new byte[32];

    public static byte[] Hash(AuditLogEntry entry, ReadOnlySpan<byte> key) => HMACSHA256.HashData(key, Canonical(entry));

    /// <summary>
    /// The entry's fields, in a fixed order, as a JSON array of strings: unambiguous, and the same bytes on every machine
    /// (a lone UTF-16 surrogate encodes as U+FFFD). Version 2 adds the demo session after the support session; entries keep
    /// the version they were written with. AuditChainEncodingTests pins the bytes of both.
    /// </summary>
    internal static byte[] Canonical(AuditLogEntry entry) => entry.ChainVersion switch
    {
        1 or 2 => JsonSerializer.SerializeToUtf8Bytes<string?[]>(
        [
            entry.ChainVersion == 1 ? "audit-chain/v1" : "audit-chain/v2",
            entry.Id.ToString("D"),
            entry.TenantId?.ToString("D"),
            entry.Seq.ToString(CultureInfo.InvariantCulture),
            (entry.OccurredAtUtc.Kind == DateTimeKind.Local ? entry.OccurredAtUtc.ToUniversalTime() : entry.OccurredAtUtc)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
            entry.ActorType.ToString(),
            entry.ActorId?.ToString("D"),
            entry.ActorName,
            entry.UserId?.ToString("D"),
            entry.SupportSessionId?.ToString("D"),
            .. entry.ChainVersion == 1 ? Array.Empty<string?>() : [entry.DemoSessionId?.ToString("D")],
            entry.IpAddress,
            entry.UserAgent,
            entry.TraceId,
            entry.Action,
            entry.EntityType,
            entry.EntityKey,
            entry.Changes,
            entry.Reason,
            entry.KeyId,
            Convert.ToHexString(entry.PrevHash),
        ]),
        _ => throw new NotSupportedException($"Audit chain version {entry.ChainVersion} isn't known."),
    };

    public static bool IsKnown(byte version) => version is >= 1 and <= CurrentVersion;
}
