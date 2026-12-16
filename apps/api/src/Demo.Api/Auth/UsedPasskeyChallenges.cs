using System.Collections.Concurrent;

namespace Demo.Api.Auth;

/// <summary>
/// Challenges of passkey sign-ins that already succeeded. Identity keeps a ceremony's challenge only in the browser's
/// cookie, so a copied cookie and assertion would sign in again within the ceremony's 5 minutes from an authenticator
/// that keeps its sign count at 0. Kept in memory: the API runs as one instance (D11.1).
/// </summary>
internal sealed class UsedPasskeyChallenges(TimeProvider timeProvider)
{
    private static readonly TimeSpan _ceremonyLifetime = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);

    /// <summary>Marks <paramref name="challenge"/> used; false when it already was.</summary>
    public bool TryUse(string challenge)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (used, expiresAt) in _used)
        {
            if (expiresAt <= now)
            {
                _used.TryRemove(used, out _);
            }
        }

        return _used.TryAdd(challenge, now + _ceremonyLifetime);
    }
}
