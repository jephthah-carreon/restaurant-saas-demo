using System.Buffers.Text;
using System.ComponentModel.DataAnnotations;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

/// <summary>"Your MFA" on a tenant host: an authenticator app, recovery codes and passkeys for the signed-in account.</summary>
internal static class MfaEndpoints
{
    public const string DemoPersonaCode = "mfa.demo_persona";
    public const string AuthenticatorOnCode = "mfa.authenticator_on";
    public const string CodeInvalidCode = "mfa.code_invalid";
    public const string OffCode = "mfa.off";
    public const string RequiredByTenantCode = "mfa.required_by_tenant";

    private const string Issuer = "Restaurant%20Demo";

    public static void Map(RouteGroupBuilder auth)
    {
        var mfa = auth.MapGroup("/mfa")
            .WithTags("Your MFA")
            .RequireAuthorization()
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            })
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
                .Select(passkey => new PasskeyResponse(Base64Url.EncodeToString(passkey.CredentialId), passkey.Name ?? string.Empty, passkey.CreatedAt))
                .ToList(),
            await mfa.RequiredByTenantAsync(cancellationToken)));
    }

    private static async Task<Results<Ok<AuthenticatorSetupResponse>, ProblemHttpResult>> SetUpAuthenticatorAsync(
        UserManager<User> users, MfaAccount mfa, HttpContext context)
    {
        if (await ChangeableAccountAsync(users, context) is not { } user)
        {
            return await RefusedAsync(users, context);
        }

        if (await users.GetAuthenticatorKeyAsync(user) is not null)
        {
            return Problem(StatusCodes.Status409Conflict, "Authenticator already on",
                "Turn the authenticator app off before setting up another one.", AuthenticatorOnCode);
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
        UserManager<User> users,
        MfaAccount mfa,
        AuthenticatorCodes codes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(users, context) is not { } user)
        {
            return await RefusedAsync(users, context);
        }

        if (await mfa.PendingKeyAsync(user) is not { } key || !await codes.VerifyAsync(user, request.Code, key))
        {
            return Problem(StatusCodes.Status400BadRequest, "Code not accepted",
                "The code doesn't match the authenticator app being set up, or it has expired. Start the setup again if it keeps failing.",
                CodeInvalidCode);
        }

        if (!(await mfa.TurnOnAuthenticatorAsync(user, key, cancellationToken)).Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.Ok(new RecoveryCodesResponse(await mfa.CodesIfNoneLeftAsync(user)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> TurnOffAuthenticatorAsync(
        UserManager<User> users, MfaAccount mfa, HttpContext context, CancellationToken cancellationToken)
    {
        if (await ChangeableAccountAsync(users, context) is not { } user)
        {
            return await RefusedAsync(users, context);
        }

        if (await users.GetAuthenticatorKeyAsync(user) is null)
        {
            return TypedResults.NoContent();
        }

        if ((await users.GetPasskeysAsync(user)).Count == 0 && await mfa.RequiredByTenantAsync(cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "MFA required",
                "This restaurant requires MFA for all staff. Add a passkey before turning the authenticator app off.",
                RequiredByTenantCode);
        }

        if (!(await mfa.TurnOffAuthenticatorAsync(user, cancellationToken)).Succeeded)
        {
            return AccountChanged();
        }

        await mfa.ReissueCookieAsync(context.User, user);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> NewRecoveryCodesAsync(
        UserManager<User> users, MfaAccount mfa, HttpContext context)
    {
        if (await ChangeableAccountAsync(users, context) is not { } user)
        {
            return await RefusedAsync(users, context);
        }

        if (!user.TwoFactorEnabled)
        {
            return Problem(StatusCodes.Status409Conflict, "MFA is off",
                "Recovery codes come with MFA. Set up an authenticator app or a passkey first.", OffCode);
        }

        return await mfa.NewCodesAsync(user) is { } recoveryCodes
            ? TypedResults.Ok(new RecoveryCodesResponse(recoveryCodes))
            : AccountChanged();
    }

    /// <summary>The signed-in account, unless it is a demo persona, which is shared and so keeps its MFA as seeded.</summary>
    private static async Task<User?> ChangeableAccountAsync(UserManager<User> users, HttpContext context) =>
        await users.GetUserAsync(context.User) is { IsDemoPersona: false } user ? user : null;

    private static async Task<ProblemHttpResult> RefusedAsync(UserManager<User> users, HttpContext context) =>
        await users.GetUserAsync(context.User) is null
            ? AccountGone()
            : Problem(StatusCodes.Status403Forbidden, "Not available for demo accounts",
                "Demo accounts are shared, so their MFA can't be changed.", DemoPersonaCode);

    private static ProblemHttpResult AccountGone() => TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);

    private static ProblemHttpResult AccountChanged() => TypedResults.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Change failed",
        detail: "Your account changed while saving this. Try again.");

    private static ProblemHttpResult Problem(int status, string title, string detail, string code) => TypedResults.Problem(
        statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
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

/// <summary>A code from the authenticator app being set up.</summary>
public sealed record ConfirmAuthenticatorRequest
{
    /// <summary>The 6-digit code the app shows now.</summary>
    [Required, RegularExpression("^[0-9]{6}$")]
    public required string Code { get; init; }
}
