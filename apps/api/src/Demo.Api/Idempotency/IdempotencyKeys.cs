using System.Security.Cryptography;
using System.Text.Json;
using Demo.Data;
using Demo.Platform.Idempotency;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Idempotency;

/// <summary>An answer as it is kept and given again. Other headers are lost, so an endpoint with a key sets no cookies.</summary>
internal sealed record KeptResponse(int Status, string? ContentType, string? Location, string? ETag, string? CacheControl, byte[] Body);

internal enum ClaimOutcome
{
    /// <summary>This request holds the key and does the work.</summary>
    Claimed,

    /// <summary>The work was done before; its answer is given again.</summary>
    Answered,

    /// <summary>Another request is doing the work now.</summary>
    InProgress,

    /// <summary>The work was done before, but its answer can't be read any more: its customer was erased, or the keys it was encrypted with are gone.</summary>
    Unreadable,

    /// <summary>The key belongs to a different request.</summary>
    Reused,
}

/// <summary>
/// The current restaurant's idempotency keys. The primary key lets one request in; every later write names the claim it
/// belongs to, so a request that lost its key can't answer for the one that took over.
/// </summary>
internal sealed class IdempotencyKeys(DemoDbContext db, IDataProtectionProvider protection, TimeProvider timeProvider)
{
    private readonly IDataProtector _protector = protection.CreateProtector("Demo.Api.Idempotency.Response.v1");

    public async Task<(ClaimOutcome Outcome, KeptResponse? Response)> ClaimAsync(
        Guid key, Guid claimId, byte[] requestHash, Guid? orderId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (await FindAsync(key, cancellationToken) is { } row)
        {
            return await ReadAsync(row, claimId, requestHash, orderId, now);
        }

        db.IdempotencyKeys.Add(new() { Key = key, ClaimId = claimId, RequestHash = requestHash, OrderId = orderId, CreatedAtUtc = now });
        try
        {
            // From here on the key is held, so a client that goes away no longer stops anything.
            await db.SaveChangesAsync(CancellationToken.None);
            return (ClaimOutcome.Claimed, null);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2627 })
        {
            // Another request with the key got in between the look and the save.
            return await FindAsync(key, cancellationToken) is { } other
                ? await ReadAsync(other, claimId, requestHash, orderId, now)
                : (ClaimOutcome.InProgress, null);
        }
        finally
        {
            // The endpoint shares this context, and must not save this row again.
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Keeps the answer. The work is done, so this doesn't stop when the client goes away.</summary>
    public Task CompleteAsync(Guid key, Guid claimId, KeptResponse response)
    {
        var kept = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(response));
        return Held(key, claimId).ExecuteUpdateAsync(set => set.SetProperty(row => row.Response, kept), CancellationToken.None);
    }

    /// <summary>
    /// Lets the key go: nothing was done, so it can be sent again. The row is aged past its day instead of deleted, since
    /// only the cleanup job may delete here.
    /// </summary>
    public Task ReleaseAsync(Guid key, Guid claimId)
    {
        var past = timeProvider.GetUtcNow().UtcDateTime - IdempotencyKey.Kept;
        return Held(key, claimId).ExecuteUpdateAsync(set => set.SetProperty(row => row.CreatedAtUtc, past), CancellationToken.None);
    }

    private IQueryable<IdempotencyKey> Held(Guid key, Guid claimId) =>
        db.IdempotencyKeys.Where(row => row.Key == key && row.ClaimId == claimId && row.Response == null);

    private Task<IdempotencyKey?> FindAsync(Guid key, CancellationToken cancellationToken) =>
        db.IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(row => row.Key == key, cancellationToken);

    private async Task<(ClaimOutcome Outcome, KeptResponse? Response)> ReadAsync(
        IdempotencyKey row, Guid claimId, byte[] requestHash, Guid? orderId, DateTime now)
    {
        var expired = row.CreatedAtUtc <= now - IdempotencyKey.Kept;
        if (!expired && !row.RequestHash.AsSpan().SequenceEqual(requestHash))
        {
            return (ClaimOutcome.Reused, null);
        }

        if (!expired && row.Response is { } kept)
        {
            try
            {
                return (ClaimOutcome.Answered, JsonSerializer.Deserialize<KeptResponse>(_protector.Unprotect(kept)));
            }
            catch (CryptographicException)
            {
                return (ClaimOutcome.Unreadable, null);
            }
        }

        if (!expired && row.CreatedAtUtc > now - IdempotencyKey.HeldFor)
        {
            return (ClaimOutcome.InProgress, null);
        }

        var takenOver = await db.IdempotencyKeys
            .Where(other => other.Key == row.Key && other.ClaimId == row.ClaimId && (expired || other.Response == null))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(other => other.ClaimId, claimId)
                    .SetProperty(other => other.RequestHash, requestHash)
                    .SetProperty(other => other.OrderId, orderId)
                    .SetProperty(other => other.CreatedAtUtc, now)
                    .SetProperty(other => other.Response, (byte[]?)null),
                CancellationToken.None);
        return (takenOver == 1 ? ClaimOutcome.Claimed : ClaimOutcome.InProgress, null);
    }
}
