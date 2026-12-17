using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Data;
using Demo.Data.Access;
using Demo.Platform.Access;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// Staff invites (D7.4 (2)): a member with <c>staff.write</c> invites someone by email to a role and stores within their
/// own (the grant ceiling), and the person accepts on the restaurant's host, with a new account or the one they have.
/// </summary>
internal static class InviteEndpoints
{
    private const string OpenInviteIndex = "IX_Invite_Open";
    private const int MaxInviterNameInSubject = 120;

    public static void MapBackoffice(RouteGroupBuilder backoffice)
    {
        backoffice.MapPost("/staff/invites", InviteAsync)
            .WithTags("Staff")
            .RequirePermission(Permissions.Staff.Write)
            .WithSummary("Invite someone to join this restaurant")
            .WithDescription("Adds the member and emails them a link, valid for 7 days and usable once, from this host. The role and "
                + "stores must be within yours. A shared demo restaurant can't invite.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    public static void MapAuth(RouteGroupBuilder auth)
    {
        var invites = auth.MapGroup("/invites").WithTags("Auth");
        invites.MapPost("/lookup", LookupAsync)
            .AllowAnonymousAccess()
            .WithRateLimit(RateLimits.SignIn)
            .WithSummary("Read an invite before accepting it")
            .WithDescription("The token from the invite link. Every invite that can't be accepted (wrong, used, revoked, expired, or for "
                + "another restaurant) gets the same answer.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        invites.MapPost("/accept", AcceptAsync)
            .AllowAnonymousAccess()
            .WithRateLimit(RateLimits.SignIn)
            .WithSummary("Accept an invite")
            .WithDescription("Joins with a new account for the invited email, or with the existing account's password. Accepting "
                + "proves the email. Then sign in as usual, with MFA when the account or restaurant needs it. A browser signed in "
                + "as another account is refused.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Created<InviteResponse>, ProblemHttpResult>> InviteAsync(
        InviteRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        UserManager<User> users,
        IEmailOutbox emails,
        TimeProvider timeProvider,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var access = await members.GetAsync(cancellationToken)
            ?? throw new InvalidOperationException("A staff.write endpoint ran without a member.");
        if (await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.InviteSharedTenant, "This is a shared demo restaurant, so it can't invite people.");
        }

        var normalizedEmail = users.NormalizeEmail(request.Email);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (await users.FindByEmailAsync(request.Email) is { } existing
            && await db.Memberships.IncludeArchived().AnyAsync(membership => membership.UserId == existing.Id, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.InviteAlreadyMember, "That email already belongs to a member here.");
        }

        var unaccepted = await db.Invites
            .Where(invite => invite.NormalizedEmail == normalizedEmail && invite.AcceptedAtUtc == null && invite.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        if (unaccepted.Any(invite => invite.ExpiresAtUtc > now))
        {
            return ApiProblems.For(ErrorCatalogue.InvitePending, "That email already has an open invite here.");
        }

        var role = await db.Roles.Where(role => role.Id == request.RoleId).Select(role => new { role.Id, role.SystemKey })
            .SingleOrDefaultAsync(cancellationToken);
        var storeIds = request.StoreIds.Distinct().ToList();
        var knownStores = await db.Stores.CountAsync(store => storeIds.Contains(store.Id), cancellationToken);
        if (role is null || knownStores != storeIds.Count || request.AllStores == (storeIds.Count > 0))
        {
            return ApiProblems.For(ErrorCatalogue.Rejected, "Pick a role and either every store or some of this restaurant's stores.");
        }

        var membershipId = SequentialIds.New();
        var rolePermissions = RolePermissions.Effective(
            role.SystemKey,
            await db.RolePermissions.Where(permission => permission.RoleId == role.Id).Select(permission => permission.PermissionKey)
                .ToListAsync(cancellationToken));
        var stores = request.AllStores ? StoreScope.All : StoreScope.Only(storeIds);
        var check = GrantCeiling.CheckAssign(access.AsGrantor(), membershipId, rolePermissions, stores);
        if (!check.IsAllowed)
        {
            return check.Outcome == GrantOutcome.ExceedsStores
                ? ApiProblems.For(ErrorCatalogue.GrantRefused, "You can only give access to stores you work in.")
                : ApiProblems.For(
                    ErrorCatalogue.GrantRefused,
                    "You can only give a role whose permissions you hold yourself.",
                    [new("missing", check.Missing)]);
        }

        // An expired invite gives way to the new one: it and the member it made are ended first, so the person has one
        // record and the open-invite index never sees two.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await RevokeAsync(db, unaccepted, now, cancellationToken);
        db.Memberships.Add(new Membership
        {
            Id = membershipId,
            RoleId = role.Id,
            DisplayName = request.DisplayName,
            AllStores = request.AllStores,
        });
        db.MembershipStores.AddRange(storeIds.Select(storeId => new MembershipStore { MembershipId = membershipId, StoreId = storeId }));
        var (token, hash) = AccountTokens.New();
        var invite = new Invite
        {
            Id = SequentialIds.New(),
            MembershipId = membershipId,
            Email = request.Email,
            NormalizedEmail = normalizedEmail,
            TokenHash = hash,
            ExpiresAtUtc = now + AccountTokens.InviteLifetime,
        };
        db.Invites.Add(invite);
        emails.Enqueue(new EmailMessage(
            request.Email,
            Subject(access.DisplayName),
            $"You've been invited to join as {request.DisplayName}.\n\nAccept within 7 days: {AccountLinks.For(context, "accept-invite", token)}"
                + "\n\nIf you weren't expecting this, ignore this email."));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 } sql
            && sql.Message.Contains(OpenInviteIndex, StringComparison.Ordinal))
        {
            return ApiProblems.For(ErrorCatalogue.InvitePending, "That email already has an open invite here.");
        }

        return TypedResults.Created((string?)null, new InviteResponse(invite.Id, membershipId, AsInstant(invite.ExpiresAtUtc)));
    }

    private static async Task<Results<Ok<InviteLookupResponse>, ProblemHttpResult>> LookupAsync(
        InviteTokenRequest request,
        DemoDbContext db,
        UserManager<User> users,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (await OpenInviteAsync(db, request.Token, timeProvider, cancellationToken) is not { } open)
        {
            return InviteInvalid();
        }

        return TypedResults.Ok(new InviteLookupResponse(
            open.Invite.Email, open.Member.DisplayName, AsInstant(open.Invite.ExpiresAtUtc), await users.FindByEmailAsync(open.Invite.Email) is not null));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> AcceptAsync(
        AcceptInviteRequest request,
        DemoDbContext db,
        UserManager<User> users,
        FailedAttempts failedAttempts,
        UnknownAccountPassword unknownAccount,
        SignInAttemptLock attemptLock,
        IMemberAccessCache memberAccess,
        ITenantContext tenant,
        TimeProvider timeProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await OpenInviteAsync(db, request.Token, timeProvider, cancellationToken) is not { } open)
        {
            return InviteInvalid();
        }

        var invite = open.Invite;
        if (context.User.Identity?.IsAuthenticated == true
            && (await users.GetUserAsync(context.User))?.NormalizedEmail != invite.NormalizedEmail)
        {
            return ApiProblems.For(ErrorCatalogue.InviteWrongAccount, "This invite is for another email. Sign out, then open the link again.");
        }

        // Accepting with an existing account checks its password, so it takes the same turns as sign-in (D7.3 (5)).
        using var emailTurn = await attemptLock.AcquireAsync(SignInAttemptLock.ForEmail(invite.NormalizedEmail), cancellationToken);
        var user = await users.FindByEmailAsync(invite.Email);
        var isNew = user is null;
        using var accountTurn = user is null ? null : await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);
        if (user is not null)
        {
            await db.Entry(user).ReloadAsync(cancellationToken);
            if (user.PasswordHash is null || await users.IsLockedOutAsync(user) || !await users.CheckPasswordAsync(user, request.Password))
            {
                if (user.PasswordHash is null)
                {
                    unknownAccount.Check(request.Password);
                }

                await failedAttempts.CountAsync(user.Id, cancellationToken);
                return ApiProblems.For(ErrorCatalogue.SignInFailed, "That isn't the password for this email's account.");
            }

            if (await db.Memberships.IncludeArchived().AnyAsync(membership => membership.UserId == user.Id, cancellationToken))
            {
                return ApiProblems.For(ErrorCatalogue.InviteAlreadyMember, "This account is already a member here.");
            }
        }
        else
        {
            user = new User { Id = SequentialIds.New(), UserName = invite.Email, Email = invite.Email };
            var weak = await PasswordFailuresAsync(users, user, request.Password);
            if (weak.Count > 0)
            {
                return ApiProblems.Validation(nameof(request.Password), weak);
            }
        }

        // The account, its link to the member and the used invite are saved together, or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (isNew && !(await users.CreateAsync(user, request.Password)).Succeeded)
            {
                return InviteInvalid();
            }

            user.EmailConfirmed = true;
            open.Member.UserId = user.Id;
            invite.AcceptedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return InviteInvalid();
        }

        await memberAccess.ForgetMemberAsync(tenant.TenantId!.Value, user.Id, CancellationToken.None);
        return TypedResults.NoContent();
    }

    /// <summary>The password rules' failures for a new password.</summary>
    internal static async Task<List<string>> PasswordFailuresAsync(UserManager<User> users, User user, string password)
    {
        var failures = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            failures.AddRange(result.Errors.Select(error => error.Description));
        }

        return failures;
    }

    private static async Task RevokeAsync(DemoDbContext db, List<Invite> invites, DateTime now, CancellationToken cancellationToken)
    {
        if (invites.Count == 0)
        {
            return;
        }

        var memberIds = invites.Select(invite => invite.MembershipId).ToList();
        foreach (var member in await db.Memberships
            .Where(membership => memberIds.Contains(membership.Id) && membership.UserId == null)
            .ToListAsync(cancellationToken))
        {
            member.ArchivedAtUtc = now;
        }

        foreach (var invite in invites)
        {
            invite.RevokedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The invite with this token and its member, when it can still be accepted: not used, revoked or expired, and its
    /// member not removed.
    /// </summary>
    private static async Task<(Invite Invite, Membership Member)?> OpenInviteAsync(
        DemoDbContext db, string token, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var hash = AccountTokens.Hash(token);
        var invite = await db.Invites.SingleOrDefaultAsync(invite => invite.TokenHash == hash, cancellationToken);
        if (invite is null || !invite.IsOpen(timeProvider.GetUtcNow().UtcDateTime))
        {
            return null;
        }

        var member = await db.Memberships.SingleOrDefaultAsync(
            membership => membership.Id == invite.MembershipId && membership.UserId == null, cancellationToken);
        return member is null ? null : (invite, member);
    }

    /// <summary>The inviter's name on one line and short enough that the subject always fits.</summary>
    internal static string Subject(string inviter)
    {
        var name = string.Concat(inviter.Where(character => !char.IsControl(character))).Trim();
        if (name.Length > MaxInviterNameInSubject)
        {
            var cut = char.IsHighSurrogate(name[MaxInviterNameInSubject - 2]) ? MaxInviterNameInSubject - 2 : MaxInviterNameInSubject - 1;
            name = $"{name[..cut].TrimEnd()}…";
        }

        return name.Length == 0 ? "You've been invited to join a team" : $"{name} invited you to join their team";
    }

    private static DateTimeOffset AsInstant(DateTime utc) => new(utc, TimeSpan.Zero);

    private static ProblemHttpResult InviteInvalid() =>
        ApiProblems.For(ErrorCatalogue.InviteInvalid, "This invite link can't be used. Ask for a new invite.");
}

public sealed record InviteRequest : IValidatableObject
{
    /// <summary>One plain address, with no display name or spaces.</summary>
    [Required, EmailAddress, MaxLength(Invite.MaxEmailLength)]
    public required string Email { get; init; }

    /// <summary>The name the team sees, on one line.</summary>
    [Required, MaxLength(200)]
    public required string DisplayName { get; init; }

    public required Guid RoleId { get; init; }

    public bool AllStores { get; init; }

    [MaxLength(100)]
    public IReadOnlyList<Guid> StoreIds { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Email is not null && EmailSenders.PlainAddress(Email) is null)
        {
            yield return new ValidationResult("Enter one email address, with no name or spaces.", [nameof(Email)]);
        }

        if (DisplayName?.Any(char.IsControl) == true)
        {
            yield return new ValidationResult("Keep the name on one line.", [nameof(DisplayName)]);
        }
    }
}

public sealed record InviteResponse(Guid InviteId, Guid MembershipId, DateTimeOffset ExpiresAt);

public sealed record InviteTokenRequest
{
    [Required, MaxLength(100)]
    public required string Token { get; init; }
}

public sealed record InviteLookupResponse(string Email, string DisplayName, DateTimeOffset ExpiresAt, bool AccountExists);

public sealed record AcceptInviteRequest
{
    [Required, MaxLength(100)]
    public required string Token { get; init; }

    [Required, MaxLength(512)]
    public required string Password { get; init; }
}
