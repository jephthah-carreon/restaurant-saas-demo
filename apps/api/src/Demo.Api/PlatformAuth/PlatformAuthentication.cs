namespace Demo.Api.PlatformAuth;

/// <summary>Names and lifetimes of the platform staff sign-in on the admin host (D1.2c, D7.3 (3), D7.5 (3)).</summary>
internal static class PlatformAuthentication
{
    public const string Scheme = "Platform";

    /// <summary>The default scheme: the platform session on the admin host, the tenant session elsewhere.</summary>
    public const string HostSessionScheme = "HostSession";
    public const string SecondFactorScheme = "Platform.SecondFactor";

    /// <summary>A full session: signed in with MFA.</summary>
    public const string StaffPolicy = "PlatformStaff";

    /// <summary>Any session, including one that can only set MFA up.</summary>
    public const string SetupAllowedPolicy = "PlatformMfaSetupAllowed";

    public const string SessionCookieName = "__Host-platform-session";
    public const string SecondFactorCookieName = "__Host-platform-two-factor";

    /// <summary>A session ends after this long without a request.</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromMinutes(30);

    /// <summary>A session ends this long after sign-in, however active it stays.</summary>
    public static readonly TimeSpan Absolute = TimeSpan.FromHours(8);

    /// <summary>How long MFA counts as recent for risky actions.</summary>
    public static readonly TimeSpan StepUpWindow = TimeSpan.FromMinutes(5);

    /// <summary>How often a session's account is checked for a changed security stamp.</summary>
    public static readonly TimeSpan StampCheck = TimeSpan.FromMinutes(5);

    /// <summary>How long a correct password waits for the second factor.</summary>
    public static readonly TimeSpan SecondFactor = TimeSpan.FromMinutes(5);
}

/// <summary>Claims a platform session's cookie carries besides the account id and security stamp.</summary>
internal static class PlatformClaimTypes
{
    /// <summary>When the session signed in (Unix seconds); the 8-hour limit counts from here.</summary>
    public const string SignedInAt = "platform:signed_in_at";

    /// <summary>When the session last gave a second factor (Unix seconds); absent until MFA is set up.</summary>
    public const string MfaAt = "platform:mfa_at";

    /// <summary>Present on a session whose account has no MFA yet: it may only set MFA up.</summary>
    public const string MfaSetup = "platform:mfa_setup";

    /// <summary>On a demo admin's session (D1.2m): 2 hours long, step-up counted as done.</summary>
    public const string Demo = "platform:demo";

    public const string DemoValue = "true";
}
