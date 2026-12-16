namespace Demo.Platform.Tenancy;

/// <summary>Claim types that tie a signed-in user to a tenant.</summary>
public static class TenantClaimTypes
{
    /// <summary>The id of the tenant the session was signed in to.</summary>
    public const string TenantId = "tenant_id";

    /// <summary>The id of the session's row, which each request checks.</summary>
    public const string SessionId = "sid";

    /// <summary>On a session that must set up MFA before anything else; its value is <c>required</c>.</summary>
    public const string MfaSetup = "mfa_setup";

    /// <summary>On a demo persona's session (D7.2 (1)): the session's id, which tells visitors sharing the persona apart.</summary>
    public const string DemoSession = "demo_session";
}
