using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Api.Realtime;
using Demo.Data;
using Demo.Platform.Audit;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// Password reset on a tenant host (D7.4 (3)): the link returns to the host it was requested on, lasts 30 minutes and
/// works once; a reset signs out every session and doesn't sign in, so MFA still applies at the next sign-in.
/// </summary>
internal static class PasswordResetEndpoints
{
    public static void Map(RouteGroupBuilder auth)
    {
        var reset = auth.MapGroup("/password-reset").WithTags("Auth");
        reset.MapPost("/", RequestAsync)
            .AllowAnonymousAccess()
            .WithRateLimit(RateLimits.SignIn)
            .WithSummary("Email a password-reset link")
            .WithDescription("Always 202, whether or not the email has an account in this restaurant; when it has, a link valid for "
                + "30 minutes is emailed, at most once in 5 minutes. Demo personas can't be reset.")
            .ProducesValidationProblem();
        reset.MapPost("/confirm", ConfirmAsync)
            .AllowAnonymousAccess()
            .WithRateLimit(RateLimits.SignIn)
            .WithSummary("Set a new password with a reset link")
            .WithDescription("Works once, within 30 minutes, on the host the link came from. Ends the account's sessions in this restaurant "
                + "at once and in others within 5 minutes; sign in again afterwards, with MFA if the account has it.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Accepted> RequestAsync(
        PasswordResetRequest request,
        DemoDbContext db,
        UserManager<User> users,
        SessionStore sessions,
        PasswordResets resets,
        IEmailOutbox emails,
        SignInAttemptLock attemptLock,
        ITenantContext tenant,
        TimeProvider timeProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        // The email's turn comes first, as at sign-in, so waiting doesn't tell which emails have accounts.
        using var emailTurn = await attemptLock.AcquireAsync(SignInAttemptLock.ForEmail(users.NormalizeEmail(request.Email)), cancellationToken);
        var user = await users.FindByEmailAsync(request.Email);
        using var accountTurn = user is null ? null : await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);

        // Demo personas are shared, so nobody resets them (as with MFA). A link sent in the last few minutes isn't sent
        // again, so repeated requests can't use up the day's mail (D19.2 (5)).
        if (user?.Email is not null && !user.IsDemoPersona && !user.IsLockedByStaff
            && await sessions.FindMembershipAsync(user.Id, cancellationToken) is not null
            && !await resets.SentSinceAsync(user.Id, now - PasswordResets.Cooldown, cancellationToken))
        {
            var (token, hash) = AccountTokens.New();
            db.PasswordResets.Add(new PasswordReset
            {
                Id = SequentialIds.New(),
                UserId = user.Id,
                TenantId = tenant.TenantId!.Value,
                TokenHash = hash,
                CreatedAtUtc = now,
                ExpiresAtUtc = now + AccountTokens.PasswordResetLifetime,
            });
            emails.Enqueue(new EmailMessage(
                user.Email,
                "Reset your password",
                "Someone asked to reset the password for this email.\n\n"
                    + $"Set a new one within 30 minutes: {AccountLinks.For(AccountLinks.RequestHost(context), "reset-password", token)}\n\n"
                    + "If it wasn't you, ignore this email; your password stays the same."));
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> ConfirmAsync(
        ConfirmPasswordResetRequest request,
        DemoDbContext db,
        UserManager<User> users,
        SessionStore sessions,
        PasswordResets resets,
        LiveConnections connections,
        SignInAttemptLock attemptLock,
        IAuditWriter audit,
        ITenantContext tenant,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var hash = AccountTokens.Hash(request.Token);
        var reset = await db.PasswordResets.SingleOrDefaultAsync(row => row.TokenHash == hash, cancellationToken);
        if (reset is null || reset.UsedAtUtc is not null || reset.ExpiresAtUtc <= now || reset.TenantId != tenant.TenantId
            || await users.FindByIdAsync(reset.UserId.ToString()) is not { } user)
        {
            return ResetInvalid();
        }

        var failures = await InviteEndpoints.PasswordFailuresAsync(users, user, request.NewPassword);
        if (failures.Count > 0)
        {
            return ApiProblems.Validation(nameof(request.NewPassword), failures);
        }

        // A sign-in holds this turn from its password check to its session, so none can start with the old password after
        // this ends the others.
        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);

        // The claim, the new password and the ended links and sessions are saved together, so a failure leaves the link
        // usable and the password as it was.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await resets.ClaimAsync(reset.Id, now, cancellationToken))
        {
            return ResetInvalid();
        }

        await db.Entry(user).ReloadAsync(cancellationToken);
        if (user.IsLockedByStaff)
        {
            return ResetInvalid();
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, request.NewPassword);
        if (!user.TwoFactorEnabled)
        {
            // With MFA on, the lockout also limits guesses at the second factor, which a reset link doesn't prove.
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
        }

        audit.Record(new AuditIntent("account.password_reset", nameof(User), user.Id.ToString("D")));
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, "The account changed at the same moment. Try the link again.");
        }

        await resets.ForgetOthersAsync(user.Id, now, cancellationToken);
        await sessions.RevokeOthersAsync(Guid.Empty, user.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        connections.CloseUser(reset.TenantId, user.Id);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult ResetInvalid() =>
        ApiProblems.For(ErrorCatalogue.PasswordResetInvalid, "This reset link can't be used. Ask for a new one.");
}

/// <summary>Marks reset links used. The system writes these rows, so they aren't audited.</summary>
internal sealed class PasswordResets(DemoDbContext db)
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(5);

    /// <summary>Whether the account was sent a link in this restaurant that is still unused and newer than <paramref name="sinceUtc"/>.</summary>
    public Task<bool> SentSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken cancellationToken) =>
        db.PasswordResets.AnyAsync(reset => reset.UserId == userId && reset.UsedAtUtc == null && reset.CreatedAtUtc > sinceUtc, cancellationToken);

    /// <summary>Marks the link used; <see langword="false"/> when another request used it first.</summary>
    public async Task<bool> ClaimAsync(Guid resetId, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PasswordResets
            .Where(reset => reset.Id == resetId && reset.UsedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(reset => reset.UsedAtUtc, nowUtc), cancellationToken) == 1;

    /// <summary>Ends the account's other open links in this restaurant, so an older email can't undo the new password.</summary>
    public Task ForgetOthersAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken) => db.PasswordResets
        .Where(reset => reset.UserId == userId && reset.UsedAtUtc == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(reset => reset.UsedAtUtc, nowUtc), cancellationToken);
}

public sealed record PasswordResetRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

public sealed record ConfirmPasswordResetRequest
{
    [Required, MaxLength(100)]
    public required string Token { get; init; }

    [Required, MaxLength(512)]
    public required string NewPassword { get; init; }
}
