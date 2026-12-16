using System.Text.Json;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

/// <summary>
/// Passkey ceremonies through Identity, with WebAuthn JSON passed through as is. The options call keeps the ceremony's
/// challenge in this browser's 5-minute <c>__Host-two-factor</c> cookie; checking a credential uses it up.
/// </summary>
internal static class PasskeyJson
{
    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>The checked new passkey and whom it was created for; null when the check fails or no creation is pending.</summary>
    public static async Task<Attested?> AttestAsync(SignInManager<User> signIn, JsonElement credential)
    {
        if (credential.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            var result = await signIn.PerformPasskeyAttestationAsync(credential.GetRawText());
            return result.Succeeded ? new Attested(result.Passkey, result.UserEntity) : null;
        }
        catch (InvalidOperationException)
        {
            // No creation options pending in this browser, or a sign-in's options instead.
            return null;
        }
    }

    /// <summary>The account the passkey proves and the passkey with its new sign count; null when the check fails or no sign-in is pending.</summary>
    public static async Task<Asserted?> AssertAsync(SignInManager<User> signIn, JsonElement credential)
    {
        if (credential.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            var result = await signIn.PerformPasskeyAssertionAsync(credential.GetRawText());
            return result.Succeeded ? new Asserted(result.User, result.Passkey) : null;
        }
        catch (InvalidOperationException)
        {
            // No sign-in options pending in this browser, or a creation's options instead.
            return null;
        }
    }

    public sealed record Attested(UserPasskeyInfo Passkey, PasskeyUserEntity UserEntity);

    public sealed record Asserted(User User, UserPasskeyInfo Passkey);
}
