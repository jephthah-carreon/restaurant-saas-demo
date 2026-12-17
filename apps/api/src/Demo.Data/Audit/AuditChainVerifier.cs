using System.Security.Cryptography;
using Demo.Platform.Audit;
using Demo.Platform.Security;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Audit;

/// <summary>Where a chain stopped being trustworthy: the first entry that doesn't follow from the one before it.</summary>
/// <param name="TenantId">The chain's tenant; <see langword="null"/> for the platform chain.</param>
/// <param name="Seq">The entry where the break shows; everything from here on is suspect.</param>
/// <param name="Problem">What failed: a gap, a broken link, a hash that doesn't match, or an unknown key.</param>
public sealed record AuditChainBreak(Guid? TenantId, long Seq, string Problem);

/// <summary>
/// Recomputes audit chains from their first entry and reports the first break in each. Needs a login that reads every
/// tenant's rows (the jobs login) to check them all. It finds a changed, inserted or removed entry anywhere before a
/// chain's last entry; removing a whole chain, or entries from its end, needs the chain head kept elsewhere, which
/// checkpoints bring with the jobs that delete (D5.3).
/// </summary>
public sealed class AuditChainVerifier(DemoDbContext db, ISigningKeyProvider keys)
{
    private readonly Dictionary<string, SigningKey?> _keys = [];

    public async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync(CancellationToken cancellationToken)
    {
        var chains = await db.AuditLog.AsNoTracking().Select(entry => entry.TenantId).Distinct().ToListAsync(cancellationToken);
        var breaks = new List<AuditChainBreak>();
        foreach (var tenantId in chains)
        {
            if (await VerifyAsync(tenantId, cancellationToken) is { } found)
            {
                breaks.Add(found);
            }
        }

        return breaks;
    }

    /// <summary>The first break in one chain, or <see langword="null"/> when every entry checks out.</summary>
    public async Task<AuditChainBreak?> VerifyAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        var expectedSeq = 1L;
        var previous = AuditChain.Genesis;
        await foreach (var entry in db.AuditLog.AsNoTracking().Where(entry => entry.TenantId == tenantId)
            .OrderBy(entry => entry.Seq).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (Problem(entry, expectedSeq, previous) is { } problem)
            {
                return new AuditChainBreak(tenantId, entry.Seq, problem);
            }

            previous = entry.Hash;
            expectedSeq++;
        }

        return null;
    }

    private string? Problem(AuditLogEntry entry, long expectedSeq, byte[] previous)
    {
        if (entry.Seq != expectedSeq)
        {
            return $"expected entry {expectedSeq}, found {entry.Seq}: entries are missing";
        }

        if (!entry.PrevHash.AsSpan().SequenceEqual(previous))
        {
            return "doesn't link to the entry before it";
        }

        if (!AuditChain.IsKnown(entry.ChainVersion))
        {
            return $"chain version {entry.ChainVersion} isn't known";
        }

        if (entry.ChainVersion == 1 && entry.DemoSessionId is not null)
        {
            return "a version 1 entry has a demo session, which that version's hash doesn't cover";
        }

        SigningKey? key;
        try
        {
            key = KeyFor(entry.KeyId);
        }
        catch (SigningKeyMissingException exception)
        {
            return $"signed with key '{entry.KeyId}', which can't be used: {exception.Message}";
        }

        return key is null
            ? $"signed with key '{entry.KeyId}', which isn't configured"
            : CryptographicOperations.FixedTimeEquals(AuditChain.Hash(entry, key.Secret.Span), entry.Hash)
                ? null
                : "its hash doesn't match its contents";
    }

    private SigningKey? KeyFor(string keyId)
    {
        if (!_keys.TryGetValue(keyId, out var key))
        {
            key = keys.Find(SigningKeyPurposes.AuditChain, keyId);
            _keys[keyId] = key;
        }

        return key;
    }
}
