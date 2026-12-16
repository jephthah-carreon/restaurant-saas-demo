namespace Demo.Api.Auth;

/// <summary>A way to give the second factor.</summary>
public enum MfaMethod
{
    /// <summary>A code from an authenticator app.</summary>
    Authenticator,

    /// <summary>One of the account's one-time recovery codes.</summary>
    RecoveryCode,

    /// <summary>A passkey: sign in with it instead of the password.</summary>
    Passkey,
}
