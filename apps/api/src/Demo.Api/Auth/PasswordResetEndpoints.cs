using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Data;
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
            .WithSummary("Email a password-reset link")
            .WithDescription("Always 202, whether or not the email has an account in this restaurant; when it has, a link valid for "
                + "30 minutes is emailed. A demo persona's mail stays in the app.")
            .ProducesValidationProblem();
        reset.MapPost("/confirm", ConfirmAsync)
            .AllowAnonymousAccess()
            .WithSummary("Set a new password with a reset link")
            .WithDescription("Works once, within 30 minutes, on the host the link came from. Signs out every session of the account; "
                + "sign in again afterwards, with MFA if the account has it.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static async Task<Accepted> RequestAsync(
        PasswordResetRequest request,
        DemoDbContext db,
        UserManager<User> users,
        SessionStore sessions,
        IEmailOutbox emails,
        ITenantContext tenant,
        TimeProvider timeProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user?.Email is not null && await sessions.FindMembershipAsync(user.Id, cancellationToken) is not null)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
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
            var link = $"https://{context.Request.Host}/reset-password#token={token}";
            emails.Enqueue(new EmailMessage(
                user.Email,
                "Reset your password",
                $"Someone asked to reset the password for this email.\n\nSet a new one within 30 minutes: {link}\n\n"
                    + "If it wasn't you, ignore this email; your password stays the same.",
                Demo: user.IsDemoPersona));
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

        var failures = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, request.NewPassword);
            failures.AddRange(result.Errors.Select(error => error.Description));
        }

        if (failures.Count > 0)
        {
            return ApiProblems.Validation(nameof(request.NewPassword), failures);
        }

        // Claimed first, in its own statement, so two requests with one link can't both reset.
        if (!await resets.ClaimAsync(reset.Id, now, cancellationToken))
        {
            return ResetInvalid();
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, request.NewPassword);
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        await users.UpdateSecurityStampAsync(user);
        await resets.ForgetOthersAsync(user.Id, now, cancellationToken);
        await sessions.RevokeOthersAsync(Guid.Empty, user.Id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult ResetInvalid() =>
        ApiProblems.For(ErrorCatalogue.PasswordResetInvalid, "This reset link can't be used. Ask for a new one.");
}

/// <summary>Marks reset links used. The system writes these rows, so they aren't audited.</summary>
internal sealed class PasswordResets(DemoDbContext db)
{
    /// <summary>Marks the link used; <see langword="false"/> when another request used it first.</summary>
    public async Task<bool> ClaimAsync(Guid resetId, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PasswordResets
            .Where(reset => reset.Id == resetId && reset.UsedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(reset => reset.UsedAtUtc, nowUtc), cancellationToken) == 1;

    /// <summary>Ends the account's other open links, so an older email can't undo the new password.</summary>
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
