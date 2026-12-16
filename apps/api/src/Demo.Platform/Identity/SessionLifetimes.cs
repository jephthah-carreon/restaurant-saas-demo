namespace Demo.Platform.Identity;

/// <summary>How long a tenant staff session lasts (D7.5).</summary>
public static class SessionLifetimes
{
    /// <summary>A session ends after this long without a request.</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromHours(12);

    /// <summary>A session ends this long after sign-in, however active it stays.</summary>
    public static readonly TimeSpan Absolute = TimeSpan.FromDays(7);

    /// <summary>A demo persona's session ends this long after sign-in (D7.5 (3)).</summary>
    public static readonly TimeSpan DemoAbsolute = TimeSpan.FromHours(2);

    /// <summary>How often a session's account is checked for a changed security stamp.</summary>
    public static readonly TimeSpan StampCheck = TimeSpan.FromMinutes(5);

    /// <summary>How often a session's last-seen time is written.</summary>
    public static readonly TimeSpan LastSeenUpdate = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long after its last-seen time a session row has surely ended without use: the cookie lasts at most
    /// <see cref="Idle"/> after the last request, and the row's last-seen time trails that request by up to
    /// <see cref="LastSeenUpdate"/>.
    /// </summary>
    public static readonly TimeSpan IdleEnd = Idle + LastSeenUpdate;

    /// <summary>How long a correct password waits for the second factor of an account with MFA.</summary>
    public static readonly TimeSpan SecondFactor = TimeSpan.FromMinutes(5);
}
