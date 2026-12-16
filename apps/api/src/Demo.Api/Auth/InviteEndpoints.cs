using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// Staff invites (D7.4 (2)): a member with <c>staff.write</c> invites someone by email to a role and stores within their
/// own (the grant ceiling), and the person accepts on the restaurant's host, with a new account or the one they have.
/// </summary>
internal static class InviteEndpoints
{
    public static void MapBackoffice(RouteGroupBuilder backoffice)
    {
        backoffice.MapPost("/staff/invites", InviteAsync)
            .WithTags("Staff")
            .RequirePermission(Permissions.Staff.Write)
            .WithSummary("Invite someone to join this restaurant")
            .WithDescription("Adds the member and emails them a link, valid for 7 days and usable once, from this host. The role and "
                + "stores must be within yours. A shared demo restaurant's mail stays in the app.")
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
            .WithSummary("Read an invite before accepting it")
            .WithDescription("The token from the invite link. Every invite that can't be accepted (wrong, used, revoked, expired, or for "
                + "another restaurant) gets the same answer.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        invites.MapPost("/accept", AcceptAsync)
            .AllowAnonymousAccess()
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
        var normalizedEmail = users.NormalizeEmail(request.Email);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (await users.FindByEmailAsync(request.Email) is { } existing
            && await db.Memberships.IncludeArchived().AnyAsync(membership => membership.UserId == existing.Id, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.InviteAlreadyMember, "That email already belongs to a member here.");
        }

        if (await db.Invites.AnyAsync(
            invite => invite.NormalizedEmail == normalizedEmail && invite.AcceptedAtUtc == null && invite.RevokedAtUtc == null
                && invite.ExpiresAtUtc > now,
            cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.InvitePending, "That email already has an open invite here.");
        }

        var role = await db.Roles.Where(role => role.Id == request.RoleId).Select(role => new { role.Id, role.SystemKey })
            .SingleOrDefaultAsync(cancellationToken);
        var storeIds = request.StoreIds.Distinct().ToList();
        var knownStores = await db.Stores.CountAsync(store => storeIds.Contains(store.Id), cancellationToken);
        if (role is null || knownStores != storeIds.Count || (request.AllStores && storeIds.Count > 0))
        {
            return ApiProblems.For(ErrorCatalogue.Rejected, "Pick a role and either every store or some of this restaurant's stores.");
        }

        var membershipId = SequentialIds.New();
        var rolePermissions = RolePermissions.Effective(
            role.SystemKey,
            await db.RolePermissions.Where(permission => permission.RoleId == role.Id).Select(permission => permission.PermissionKey)
                .ToListAsync(cancellationToken));
        var stores = request.AllStores ? StoreScope.All : storeIds.Count == 0 ? StoreScope.None : StoreScope.Only(storeIds);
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
        var link = $"https://{context.Request.Host}/accept-invite#token={token}";
        emails.Enqueue(new EmailMessage(
            request.Email,
            $"{access.DisplayName} invited you to join their team",
            $"You've been invited to join as {request.DisplayName}.\n\nAccept within 7 days: {link}\n\nIf you weren't expecting this, ignore this email.",
            Demo: await IsSharedDemoAsync(db, tenant, cancellationToken)));
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created((string?)null, new InviteResponse(invite.Id, membershipId, new DateTimeOffset(invite.ExpiresAtUtc, TimeSpan.Zero)));
    }

    private static async Task<Results<Ok<InviteLookupResponse>, ProblemHttpResult>> LookupAsync(
        InviteTokenRequest request,
        DemoDbContext db,
        UserManager<User> users,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (await OpenInviteAsync(db, request.Token, timeProvider, cancellationToken) is not { } invite)
        {
            return InviteInvalid();
        }

        var displayName = await db.Memberships.Where(membership => membership.Id == invite.MembershipId)
            .Select(membership => membership.DisplayName).SingleAsync(cancellationToken);
        return TypedResults.Ok(new InviteLookupResponse(
            invite.Email, displayName, new DateTimeOffset(invite.ExpiresAtUtc, TimeSpan.Zero), await users.FindByEmailAsync(invite.Email) is not null));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> AcceptAsync(
        AcceptInviteRequest request,
        DemoDbContext db,
        UserManager<User> users,
        FailedAttempts failedAttempts,
        UnknownAccountPassword unknownAccount,
        TimeProvider timeProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await OpenInviteAsync(db, request.Token, timeProvider, cancellationToken) is not { } invite)
        {
            return InviteInvalid();
        }

        if (context.User.Identity?.IsAuthenticated == true
            && !string.Equals(users.NormalizeEmail(context.User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                ?? await EmailOfAsync(users, context.User)), invite.NormalizedEmail, StringComparison.Ordinal))
        {
            return ApiProblems.For(ErrorCatalogue.InviteWrongAccount, "This invite is for another email. Sign out, then open the link again.");
        }

        var user = await users.FindByEmailAsync(invite.Email);
        if (user is null)
        {
            user = new User { Id = SequentialIds.New(), UserName = invite.Email, Email = invite.Email, EmailConfirmed = true };
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return ApiProblems.Validation(nameof(request.Password), created.Errors.Select(error => error.Description));
            }
        }
        else if (user.PasswordHash is null || await users.IsLockedOutAsync(user) || !await users.CheckPasswordAsync(user, request.Password))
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

        var membership = await db.Memberships.SingleAsync(row => row.Id == invite.MembershipId, cancellationToken);
        membership.UserId = user.Id;
        invite.AcceptedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InviteInvalid();
        }

        return TypedResults.NoContent();
    }

    private static async Task<string?> EmailOfAsync(UserManager<User> users, System.Security.Claims.ClaimsPrincipal principal) =>
        await users.GetUserAsync(principal) is { } user ? user.Email : null;

    private static async Task<Invite?> OpenInviteAsync(DemoDbContext db, string token, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var hash = AccountTokens.Hash(token);
        var invite = await db.Invites.SingleOrDefaultAsync(invite => invite.TokenHash == hash, cancellationToken);
        return invite is not null && invite.IsOpen(timeProvider.GetUtcNow().UtcDateTime) ? invite : null;
    }

    /// <summary>A shared demo restaurant's mail stays in the app (D7.4 (6)).</summary>
    private static Task<bool> IsSharedDemoAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken) =>
        db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken);

    private static ProblemHttpResult InviteInvalid() =>
        ApiProblems.For(ErrorCatalogue.InviteInvalid, "This invite link can't be used. Ask for a new invite.");
}

public sealed record InviteRequest
{
    [Required, EmailAddress, MaxLength(Invite.MaxEmailLength)]
    public required string Email { get; init; }

    [Required, MaxLength(200)]
    public required string DisplayName { get; init; }

    public required Guid RoleId { get; init; }

    public bool AllStores { get; init; }

    [MaxLength(100)]
    public IReadOnlyList<Guid> StoreIds { get; init; } = [];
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
