using System.Buffers.Text;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

/// <summary>"Your MFA" on a tenant host: an authenticator app, recovery codes and passkeys for the signed-in account.</summary>
internal static class MfaEndpoints
{
    public const int PasskeyLimit = 10;

    private const string Issuer = "Restaurant%20Demo";

    public static void Map(RouteGroupBuilder auth)
    {
        var mfa = auth.MapGroup("/mfa")
            .WithTags("Your MFA")
            .RequireSignedIn(MfaSetupPolicy.SetupAllowed)
            .NeverCached()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        mfa.MapGet("/", StatusAsync)
            .WithSummary("Your MFA methods")
            .WithDescription("Whether an authenticator app is on, how many recovery codes are left, your passkeys, and whether this "
                + "restaurant requires MFA for all staff.");
        mfa.MapPost("/authenticator/setup", SetUpAuthenticatorAsync)
            .WithSummary("Start setting up an authenticator app")
            .WithDescription("Returns a new secret to add to the app, as text and as an otpauth:// link for a QR code. It stays "
                + "inactive until a code from it is confirmed; setting up again replaces it.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapPost("/authenticator/confirm", ConfirmAuthenticatorAsync)
            .WithSummary("Turn the authenticator app on with a code from it")
            .WithDescription("Makes the secret from setup active. When the account has no recovery codes, returns 10 new ones: "
                + "they are shown only this once. Your other sessions end within 5 minutes.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapDelete("/authenticator", TurnOffAuthenticatorAsync)
            .WithSummary("Turn the authenticator app off")
            .WithDescription("Without a passkey left, MFA goes off and the recovery codes stop working. Refused when it is your "
                + "last method and this restaurant requires MFA. Your other sessions end within 5 minutes.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapPost("/recovery-codes", NewRecoveryCodesAsync)
            .WithSummary("Get 10 new recovery codes")
            .WithDescription("The old codes stop working. The new ones are shown only this once.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapPost("/passkeys/options", PasskeyCreationOptionsAsync)
            .WithSummary("Start adding a passkey")
            .WithDescription("WebAuthn creation options for navigator.credentials.create. The passkey belongs to the bare domain, so it "
                + "works in every restaurant you are a member of. Send the result to POST /api/auth/mfa/passkeys within 5 minutes.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapPost("/passkeys", AddPasskeyAsync)
            .WithSummary("Add a passkey")
            .WithDescription("Checks the credential against the options from this browser. When the account has no recovery codes, "
                + "returns 10 new ones: they are shown only this once. Up to 10 passkeys. Your other sessions end within 5 minutes.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapDelete("/passkeys/{id}", RemovePasskeyAsync)
            .WithSummary("Remove a passkey")
            .WithDescription("The id is the credential id, base64url-encoded, as GET /api/auth/mfa lists it. Refused when it is your last "
                + "method and this restaurant requires MFA. Your other sessions end within 5 minutes.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<MfaStatusResponse>, ProblemHttpResult>> StatusAsync(
        UserManager<User> users, MfaAccount mfa, HttpContext context, CancellationToken cancellationToken)
    {
        if (await users.GetUserAsync(context.User) is not { } user)
        {
            return AccountGone();
        }

        var passkeys = await users.GetPasskeysAsync(user);
        return TypedResults.Ok(new MfaStatusResponse(
            await users.GetAuthenticatorKeyAsync(user) is not null,
            await users.CountRecoveryCodesAsync(user),
            passkeys
                .OrderBy(passkey => passkey.CreatedAt)
                .Select(ToResponse)
                .ToList(),
            await mfa.RequiredByTenantAsync(cancellationToken)));
    }

    private static async Task<Results<Ok<AuthenticatorSetupResponse>, ProblemHttpResult>> SetUpAuthenticatorAsync(
        UserManager<User> users, SignInManager<User> signIn, MfaAccount mfa, HttpContext context)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (await users.GetAuthenticatorKeyAsync(user) is not null)
        {
            return ApiProblems.For(ErrorCatalogue.MfaAuthenticatorOn, "Turn the authenticator app off before setting up another one.");
        }

        if (IsSetupOnly(context) && user.TwoFactorEnabled)
        {
            return SetupOnly();
        }

        var key = users.GenerateNewAuthenticatorKey();
        if (!(await mfa.SetPendingKeyAsync(user, key)).Succeeded)
        {
            return AccountChanged();
        }

        return TypedResults.Ok(new AuthenticatorSetupResponse(
            string.Join(' ', key.ToLowerInvariant().Chunk(4).Select(group => new string(group))),
            $"otpauth://totp/{Issuer}:{Uri.EscapeDataString(user.Email ?? string.Empty)}?secret={key}&issuer={Issuer}&digits=6"));
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> ConfirmAuthenticatorAsync(
        ConfirmAuthenticatorRequest request,
        SignInManager<User> signIn,
        MfaAccount mfa,
        AuthenticatorCodes<User> codes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (IsSetupOnly(context) && user.TwoFactorEnabled)
        {
            return SetupOnly();
        }

        if (await mfa.PendingKeyAsync(user) is not { } key || !await codes.VerifyAsync(user, request.Code, key))
        {
            return ApiProblems.For(ErrorCatalogue.MfaCodeInvalid, "The code doesn't match the authenticator app being set up, or it has expired. Start the setup again if it keeps failing.");
        }

        var added = await mfa.TurnOnAuthenticatorAsync(user, key, cancellationToken);
        if (!added.Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.Ok(new RecoveryCodesResponse(added.RecoveryCodes));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> TurnOffAuthenticatorAsync(
        UserManager<User> users, SignInManager<User> signIn, MfaAccount mfa, HttpContext context, CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (await users.GetAuthenticatorKeyAsync(user) is null)
        {
            return TypedResults.NoContent();
        }

        if (IsSetupOnly(context))
        {
            return SetupOnly();
        }

        var lastMethod = await mfa.MethodCountAsync(user) == 1;
        if (lastMethod && await mfa.RequiredByTenantAsync(cancellationToken))
        {
            return RequiredByTenant("Add a passkey before turning the authenticator app off.");
        }

        if (!(await mfa.TurnOffAuthenticatorAsync(user, lastMethod, cancellationToken)).Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> NewRecoveryCodesAsync(
        UserManager<User> users, SignInManager<User> signIn, MfaAccount mfa, HttpContext context)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (!user.TwoFactorEnabled)
        {
            return ApiProblems.For(ErrorCatalogue.MfaOff, "Recovery codes come with MFA. Set up an authenticator app or a passkey first.");
        }

        if (IsSetupOnly(context))
        {
            return SetupOnly();
        }

        return await mfa.NewCodesAsync(user) is { } recoveryCodes
            ? TypedResults.Ok(new RecoveryCodesResponse(recoveryCodes))
            : AccountChanged();
    }

    private static async Task<Results<Ok<JsonElement>, ProblemHttpResult>> PasskeyCreationOptionsAsync(
        UserManager<User> users, SignInManager<User> signIn, HttpContext context)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (IsSetupOnly(context) && user.TwoFactorEnabled)
        {
            return SetupOnly();
        }

        if ((await users.GetPasskeysAsync(user)).Count >= PasskeyLimit)
        {
            return PasskeyLimitReached();
        }

        var options = await signIn.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity
        {
            Id = user.Id.ToString(),
            Name = user.Email ?? string.Empty,
            DisplayName = user.Email ?? string.Empty,
        });
        return TypedResults.Ok(PasskeyJson.Parse(options));
    }

    private static async Task<Results<Ok<PasskeyAddedResponse>, ProblemHttpResult>> AddPasskeyAsync(
        AddPasskeyRequest request,
        UserManager<User> users,
        SignInManager<User> signIn,
        MfaAccount mfa,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (IsSetupOnly(context) && user.TwoFactorEnabled)
        {
            return SetupOnly();
        }

        if ((await users.GetPasskeysAsync(user)).Count >= PasskeyLimit)
        {
            return PasskeyLimitReached();
        }

        if (await PasskeyJson.AttestAsync(signIn, request.Credential) is not { } attestation
            || attestation.UserEntity.Id != user.Id.ToString())
        {
            return ApiProblems.For(ErrorCatalogue.MfaPasskeyInvalid, "The passkey couldn't be checked, or it is already added. Start again from adding a passkey.");
        }

        var passkey = attestation.Passkey;
        passkey.Name = string.IsNullOrWhiteSpace(request.Name) ? "Passkey" : request.Name.Trim();
        var added = await mfa.AddPasskeyAsync(user, passkey, cancellationToken);
        if (!added.Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.Ok(new PasskeyAddedResponse(ToResponse(passkey), added.RecoveryCodes));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemovePasskeyAsync(
        string id, UserManager<User> users, SignInManager<User> signIn, MfaAccount mfa, HttpContext context, CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(signIn, context) is not { } user)
        {
            return await RefusedAsync(signIn, context);
        }

        if (!Base64Url.IsValid(id) || await users.GetPasskeyAsync(user, Base64Url.DecodeFromChars(id)) is not { } passkey)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "That passkey isn't on your account.");
        }

        if (IsSetupOnly(context))
        {
            return SetupOnly();
        }

        var lastMethod = await mfa.MethodCountAsync(user) == 1;
        if (lastMethod && await mfa.RequiredByTenantAsync(cancellationToken))
        {
            return RequiredByTenant("Set up an authenticator app or another passkey before removing this one.");
        }

        if (!(await mfa.RemovePasskeyAsync(user, passkey.CredentialId, lastMethod, cancellationToken)).Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.NoContent();
    }

    // A session limited to setting MFA up never gave a second factor, so it may only add the account's first method. Once
    // the account has MFA (added elsewhere), that session can still read the MFA status but can't start, add or remove a
    // method or get recovery codes: adding would make it a full session without a second factor.
    private static bool IsSetupOnly(HttpContext context) => context.User.HasClaim(TenantClaimTypes.MfaSetup, MfaSetupPolicy.RequiredValue);

    private static ProblemHttpResult SetupOnly() => ApiProblems.For(
        ErrorCatalogue.MfaSetupRequired, "This session was signed in to set MFA up. Sign in again with a second factor to change other methods.");

    private static PasskeyResponse ToResponse(UserPasskeyInfo passkey) =>
        new(Base64Url.EncodeToString(passkey.CredentialId), passkey.Name ?? string.Empty, passkey.CreatedAt);

    /// <summary>
    /// The signed-in account, unless it is a demo persona, which is shared and so keeps its MFA as seeded. A change gives
    /// the session a new cookie, so one whose security stamp is out of date is refused before its next 5-minute check.
    /// </summary>
    private static async Task<User?> ChangeableAccountAsync(SignInManager<User> signIn, HttpContext context) =>
        await signIn.ValidateSecurityStampAsync(context.User) is { IsDemoPersona: false } user ? user : null;

    private static async Task<ProblemHttpResult> RefusedAsync(SignInManager<User> signIn, HttpContext context) =>
        await signIn.ValidateSecurityStampAsync(context.User) is null
            ? AccountGone()
            : ApiProblems.For(ErrorCatalogue.MfaDemoPersona, "Demo accounts are shared, so their MFA can't be changed.");

    private static ProblemHttpResult PasskeyLimitReached() => ApiProblems.For(ErrorCatalogue.MfaPasskeyLimit, $"An account can have up to {PasskeyLimit} passkeys. Remove one before adding another.");

    private static ProblemHttpResult RequiredByTenant(string detail) => ApiProblems.For(ErrorCatalogue.MfaRequiredByTenant, "This restaurant requires MFA for all staff. " + detail);

    private static ProblemHttpResult AccountGone() => ApiProblems.For(ErrorCatalogue.Unauthenticated);

    private static ProblemHttpResult AccountChanged() =>
        ApiProblems.For(ErrorCatalogue.Conflict, "Your account changed while saving this. Try again.");

}

/// <summary>Your MFA methods.</summary>
/// <param name="Authenticator">Whether an authenticator app is on.</param>
/// <param name="RecoveryCodesLeft">How many unused recovery codes you have.</param>
/// <param name="Passkeys">Your passkeys, oldest first.</param>
/// <param name="RequiredByTenant">Whether this restaurant requires MFA for all staff.</param>
public sealed record MfaStatusResponse(bool Authenticator, int RecoveryCodesLeft, IReadOnlyList<PasskeyResponse> Passkeys, bool RequiredByTenant);

/// <summary>One of your passkeys.</summary>
/// <param name="Id">The credential's id, base64url-encoded.</param>
/// <param name="Name">The name you gave it.</param>
/// <param name="CreatedAt">When it was added.</param>
public sealed record PasskeyResponse(string Id, string Name, DateTimeOffset CreatedAt);

/// <summary>A new authenticator secret, inactive until a code from it is confirmed.</summary>
/// <param name="SharedKey">The secret to type into the app, in lowercase groups of 4.</param>
/// <param name="AuthenticatorUri">The same secret as an otpauth:// link, for a QR code.</param>
public sealed record AuthenticatorSetupResponse(string SharedKey, string AuthenticatorUri);

/// <summary>Recovery codes, shown only this once; each works once in place of a second factor.</summary>
/// <param name="RecoveryCodes">The codes; empty when the account kept the ones it had.</param>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>A passkey just added.</summary>
/// <param name="Passkey">The passkey.</param>
/// <param name="RecoveryCodes">10 new recovery codes when the account had none, shown only this once; otherwise empty.</param>
public sealed record PasskeyAddedResponse(PasskeyResponse Passkey, IReadOnlyList<string> RecoveryCodes);

/// <summary>A new passkey, as navigator.credentials.create returned it.</summary>
public sealed record AddPasskeyRequest
{
    /// <summary>The PublicKeyCredential, serialised with toJSON().</summary>
    public required JsonElement Credential { get; init; }

    /// <summary>A name to tell it apart, such as "Work laptop"; "Passkey" when left out.</summary>
    [MaxLength(64)]
    public string? Name { get; init; }
}

/// <summary>A code from the authenticator app being set up.</summary>
public sealed record ConfirmAuthenticatorRequest
{
    /// <summary>The 6-digit code the app shows now.</summary>
    [Required, RegularExpression("^[0-9]{6}$")]
    public required string Code { get; init; }
}
