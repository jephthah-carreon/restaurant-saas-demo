using System.ComponentModel.DataAnnotations;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Api.VisitorRestaurants;
using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Audit;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformUsers;

/// <summary>
/// People across tenants (D1.2g): platform staff find an account by email, lock or unlock it, reset its MFA or sign it
/// out everywhere, and manage each tenant's Owners, keeping at least one (D1.3d). Demo personas and the demo's shared
/// tenants are protected (D21.1 (7), D1.2m); demo admins only look, and only at demo personas.
/// </summary>
internal static class PlatformUserEndpoints
{
    private const string UserEntity = nameof(User);
    private const string SeededReason = "This is one of the demo's shared restaurants, so its Owners can't change.";
    private const string VisitorsReason = "This is a visitor's own restaurant, so its Owner can't change.";

    public static void Map(RouteGroupBuilder platform)
    {
        var users = platform.MapGroup("/users")
            .WithTags("Users")
            .RequirePlatformStaff();

        users.MapGet("/", FindAsync)
            .WithSummary("Find an account by email")
            .WithDescription("An exact match on the whole address, with the account's memberships in every tenant. Nothing is listed without an email.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/lock", LockAsync)
            .WithSummary("Lock an account")
            .WithDescription("The person can't sign in to any tenant until unlocked, and every session they have ends. Not for demo accounts.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/unlock", UnlockAsync)
            .WithSummary("Unlock an account")
            .WithDescription("Ends a lock by staff or by failed sign-ins. Not for demo accounts.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/reset-mfa", ResetMfaAsync)
            .RequireRecentMfa()
            .WithSummary("Reset an account's MFA")
            .WithDescription("Removes the authenticator app, passkeys and recovery codes, and ends every session. Needs MFA in the last 5 minutes. "
                + "Not for demo accounts.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/sign-out", SignOutAsync)
            .RequireRecentMfa()
            .WithSummary("Sign an account out everywhere")
            .WithDescription("Ends every session the person has, in every tenant. Needs MFA in the last 5 minutes. Not for demo accounts.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var members = platform.MapGroup("/tenants/{tenantId:guid}")
            .WithTags("Users")
            .RequirePlatformStaff();

        members.MapGet("/members", MembersAsync)
            .WithSummary("A tenant's members")
            .WithDescription("Everyone who has joined or has been invited, Owners first.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        members.MapPost("/owners", InviteOwnerAsync)
            .WithSummary("Invite an Owner")
            .WithDescription("Adds the person as an Owner who hasn't joined yet and emails them a link to the tenant's own site, valid for 7 days. "
                + "To replace an Owner, invite the new one, then remove the old one. A shared demo restaurant can't invite.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        members.MapPost("/ownership", TransferAsync)
            .RequireRecentMfa()
            .WithSummary("Transfer ownership")
            .WithDescription("Makes a member who has joined an Owner and moves the chosen Owner to Manager, together. Needs MFA in the last 5 minutes.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        members.MapDelete("/owners/{membershipId:guid}", RemoveOwnerAsync)
            .WithSummary("Remove an Owner")
            .WithDescription("Withdraws an Owner's invite, or removes an Owner who has joined and ends their sessions in this tenant. "
                + "The last Owner who has joined can't be removed.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<UserAccountResponse>, ValidationProblem, ProblemHttpResult>> FindAsync(
        string? email,
        DemoDbContext db,
        UserManager<PlatformUser> staff,
        ILookupNormalizer normalizer,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > Invite.MaxEmailLength)
        {
            return ApiProblems.Validation("Email", ["Enter the account's whole email address."]);
        }

        var normalized = normalizer.NormalizeEmail(email.Trim());
        var demoAdmin = PlatformSession.IsDemo(context.User);
        var me = VisitorRestaurantFilter.VisitorOf(staff, context);
        var id = await db.Users
            .Where(user => user.NormalizedEmail == normalized)
            .Where(user => !demoAdmin || (user.IsDemoPersona
                // Another visitor's restaurant isn't theirs to find (D1.2m).
                && !db.Memberships.IgnoreTenantFilter().Any(member => member.UserId == user.Id
                    && db.Tenants.Any(tenant => tenant.Id == member.TenantId && tenant.VisitorId != null && tenant.VisitorId != me))))
            .Select(user => (Guid?)user.Id)
            .SingleOrDefaultAsync(cancellationToken);
        return id is { } userId && await AccountAsync(db, userId, time, cancellationToken) is { } account
            ? TypedResults.Ok(account)
            : NoAccount();
    }

    private static Task<Results<Ok<UserAccountResponse>, ProblemHttpResult>> LockAsync(
        Guid id, DemoDbContext db, BulkAudit bulk, TenantLoginScopes scopes, SignInAttemptLock attemptLock, TimeProvider time, HttpContext context, CancellationToken cancellationToken) =>
        AccountActionAsync(id, db, attemptLock, context, time, async () =>
        {
            await ChangeAccountAsync(scopes, id, (users, user) =>
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = User.StaffLockEnd;
                return users.UpdateSecurityStampAsync(user);
            });
            await EndSessionsAsync(bulk, id, "user.locked", time);
        }, cancellationToken);

    private static Task<Results<Ok<UserAccountResponse>, ProblemHttpResult>> UnlockAsync(
        Guid id, DemoDbContext db, IAuditWriter audit, TenantLoginScopes scopes, SignInAttemptLock attemptLock, TimeProvider time, HttpContext context, CancellationToken cancellationToken) =>
        AccountActionAsync(id, db, attemptLock, context, time, async () =>
        {
            await ChangeAccountAsync(scopes, id, (users, user) =>
            {
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                return users.UpdateAsync(user);
            });
            await audit.WriteAsync(new AuditIntent("user.unlocked", UserEntity, id.ToString("D")), CancellationToken.None);
        }, cancellationToken);

    private static Task<Results<Ok<UserAccountResponse>, ProblemHttpResult>> ResetMfaAsync(
        Guid id, DemoDbContext db, BulkAudit bulk, TenantLoginScopes scopes, SignInAttemptLock attemptLock, TimeProvider time, HttpContext context, CancellationToken cancellationToken) =>
        AccountActionAsync(id, db, attemptLock, context, time, async () =>
        {
            await scopes.RunAsync(null, async services =>
            {
                var tenantDb = services.GetRequiredService<DemoDbContext>();
                var users = services.GetRequiredService<UserManager<User>>();
                var user = await users.FindByIdAsync(id.ToString()) ?? throw new InvalidOperationException("The account went while resetting it.");
                tenantDb.UserTokens.RemoveRange(await tenantDb.UserTokens.Where(token => token.UserId == id).ToListAsync(cancellationToken));
                tenantDb.UserPasskeys.RemoveRange(await tenantDb.UserPasskeys.Where(passkey => passkey.UserId == id).ToListAsync(cancellationToken));
                user.TwoFactorEnabled = false;
                return Succeeded(await users.UpdateSecurityStampAsync(user));
            });
            await EndSessionsAsync(bulk, id, "user.mfa_reset", time);
        }, cancellationToken);

    private static Task<Results<Ok<UserAccountResponse>, ProblemHttpResult>> SignOutAsync(
        Guid id, DemoDbContext db, BulkAudit bulk, TenantLoginScopes scopes, SignInAttemptLock attemptLock, TimeProvider time, HttpContext context, CancellationToken cancellationToken) =>
        AccountActionAsync(id, db, attemptLock, context, time, async () =>
        {
            await ChangeAccountAsync(scopes, id, (users, user) => users.UpdateSecurityStampAsync(user));
            await EndSessionsAsync(bulk, id, "user.signed_out_by_staff", time);
        }, cancellationToken);

    private static async Task<Results<Ok<MemberListResponse>, ProblemHttpResult>> MembersAsync(
        Guid tenantId, DemoDbContext db, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        if (await FindTenantAsync(db, tenantId, cancellationToken) is null)
        {
            return NoTenant();
        }

        return TypedResults.Ok(new MemberListResponse(await ListMembersAsync(db, tenantId, PlatformSession.IsDemo(context.User), time, cancellationToken)));
    }

    private static async Task<Results<Created<MemberResponse>, ValidationProblem, ProblemHttpResult>> InviteOwnerAsync(
        Guid tenantId,
        OwnerInviteRequest request,
        DemoDbContext db,
        TenantLoginScopes scopes,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return DemoBlocked();
        }

        if (await FindTenantAsync(db, tenantId, cancellationToken) is not { } tenant)
        {
            return NoTenant();
        }

        if (tenant.IsSeeded || tenant.VisitorId is not null)
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, tenant.IsSeeded ? SeededReason : VisitorsReason);
        }

        var host = await db.TenantHosts
            .Where(row => row.TenantId == tenantId && row.IsPrimary)
            .Select(row => row.Host)
            .SingleAsync(cancellationToken);
        var email = request.Email.Trim();
        var displayName = request.DisplayName.Trim();
        var result = await scopes.RunAsync(tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            await tenantDb.ProvisionRolesAsync(cancellationToken);
            await tenantDb.ProvisionMenuAsync(cancellationToken);
            var ownerRole = await tenantDb.Roles.Where(role => role.SystemKey == SystemRoleKeys.Owner).Select(role => role.Id).SingleAsync(cancellationToken);
            var membershipId = SequentialIds.New();
            services.GetRequiredService<IAuditWriter>().Record(new AuditIntent("member.owner_invited", nameof(Membership), membershipId.ToString("D")));
            return await services.GetRequiredService<InviteWriter>().CreateAsync(
                new InviteDraft(membershipId, email, displayName, ownerRole, AllStores: true, [], host, $"You've been invited to own {tenant.Name}"),
                cancellationToken);
        });
        if (result is not { Outcome: InviteOutcome.Created, Invite: { } invite })
        {
            return InviteEndpoints.Refused(result);
        }

        var member = (await ListMembersAsync(db, tenantId, demoOnly: false, time, cancellationToken))
            .Single(row => row.MembershipId == invite.MembershipId);
        return TypedResults.Created($"/api/platform/tenants/{tenantId}/members", member);
    }

    private static async Task<Results<Ok<MemberListResponse>, ProblemHttpResult>> TransferAsync(
        Guid tenantId,
        OwnershipTransferRequest request,
        DemoDbContext db,
        TenantLoginScopes scopes,
        IMemberAccessCache access,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await OwnerChangeRefusalAsync(db, tenantId, context, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var outcome = await ChangeOwnersAsync(scopes, tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            await using var transaction = await tenantDb.Database.BeginTransactionAsync(cancellationToken);

            // Takes the Owner row locks before the audited save takes the chain lock, the order removing an Owner uses.
            await tenantDb.IsLastOwnerAsync(request.FromMembershipId, cancellationToken);
            var roles = await tenantDb.Roles
                .Where(role => role.SystemKey == SystemRoleKeys.Owner || role.SystemKey == SystemRoleKeys.Manager)
                .ToDictionaryAsync(role => role.SystemKey!, role => role.Id, cancellationToken);
            var from = await tenantDb.Memberships.SingleOrDefaultAsync(membership => membership.Id == request.FromMembershipId, cancellationToken);
            var to = await tenantDb.Memberships.SingleOrDefaultAsync(membership => membership.Id == request.ToMembershipId, cancellationToken);
            if (from is null || to is null)
            {
                return (NoMember(), []);
            }

            if (from.RoleId != roles[SystemRoleKeys.Owner] || to.RoleId == roles[SystemRoleKeys.Owner]
                || from.UserId is not { } fromUser || to.UserId is not { } toUser)
            {
                return (ApiProblems.For(
                    ErrorCatalogue.MemberOwnershipRefused,
                    "Ownership moves from an Owner who has joined to a member who has joined and isn't an Owner yet."), []);
            }

            if (await tenantDb.Users.AnyAsync(user => user.Id == toUser && user.LockoutEnd == User.StaffLockEnd, cancellationToken))
            {
                return (ApiProblems.For(ErrorCatalogue.MemberOwnershipRefused, "This member's account is locked. Unlock it first."), []);
            }

            to.RoleId = roles[SystemRoleKeys.Owner];
            to.AllStores = true;
            from.RoleId = roles[SystemRoleKeys.Manager];
            services.GetRequiredService<IAuditWriter>().Record(new AuditIntent(
                "member.ownership_transferred", nameof(Membership), to.Id.ToString("D"), Details: new { FromMembershipId = from.Id }));
            await tenantDb.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (null, [fromUser, toUser]);
        });
        if (outcome.Refusal is { } refused)
        {
            return refused;
        }

        foreach (var userId in outcome.Users)
        {
            await access.ForgetMemberAsync(tenantId, userId, CancellationToken.None);
        }

        return TypedResults.Ok(new MemberListResponse(await ListMembersAsync(db, tenantId, demoOnly: false, time, cancellationToken)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveOwnerAsync(
        Guid tenantId,
        Guid membershipId,
        DemoDbContext db,
        TenantLoginScopes scopes,
        IMemberAccessCache access,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await OwnerChangeRefusalAsync(db, tenantId, context, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var outcome = await ChangeOwnersAsync(scopes, tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            await using var transaction = await tenantDb.Database.BeginTransactionAsync(cancellationToken);
            var isLast = await tenantDb.IsLastOwnerAsync(membershipId, cancellationToken);
            var member = await tenantDb.Memberships.SingleOrDefaultAsync(membership => membership.Id == membershipId, cancellationToken);
            var ownerRole = await tenantDb.Roles.Where(role => role.SystemKey == SystemRoleKeys.Owner).Select(role => role.Id).SingleAsync(cancellationToken);
            if (member is null || member.RoleId != ownerRole)
            {
                return (NoMember(), []);
            }

            if (isLast)
            {
                return (ApiProblems.For(
                    ErrorCatalogue.MemberLastOwner,
                    "This is the restaurant's only Owner who has joined and can sign in. Make another member an Owner first."), []);
            }

            services.GetRequiredService<IAuditWriter>().Record(new AuditIntent("member.owner_removed", nameof(Membership), member.Id.ToString("D")));
            if (member.UserId is not { } userId)
            {
                var invites = await tenantDb.Invites
                    .Where(invite => invite.MembershipId == member.Id && invite.AcceptedAtUtc == null && invite.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken);
                member.ArchivedAtUtc = now;
                await services.GetRequiredService<InviteWriter>().RevokeAsync(invites, now, cancellationToken);
                await tenantDb.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (null, []);
            }

            await services.GetRequiredService<SessionStore>().RevokeOthersAsync(Guid.Empty, userId, cancellationToken);
            member.ArchivedAtUtc = now;
            await tenantDb.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (null, [userId]);
        });
        if (outcome.Refusal is { } refused)
        {
            return refused;
        }

        foreach (var removed in outcome.Users)
        {
            await access.ForgetMemberAsync(tenantId, removed, CancellationToken.None);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserAccountResponse>, ProblemHttpResult>> AccountActionAsync(
        Guid id, DemoDbContext db, SignInAttemptLock attemptLock, HttpContext context, TimeProvider time, Func<Task> action, CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return DemoBlocked();
        }

        var isPersona = await db.Users.Where(user => user.Id == id).Select(user => (bool?)user.IsDemoPersona).SingleOrDefaultAsync(cancellationToken);
        if (isPersona is null)
        {
            return NoAccount();
        }

        if (isPersona.Value)
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo accounts are shared, so staff can't lock them, reset their MFA or sign them out.");
        }

        // A sign-in under way finishes first, so the change ends the session it starts.
        using (await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(id), cancellationToken))
        {
            await action();
        }

        return await AccountAsync(db, id, time, cancellationToken) is { } account ? TypedResults.Ok(account) : NoAccount();
    }

    private static Task<bool> ChangeAccountAsync(TenantLoginScopes scopes, Guid id, Func<UserManager<User>, User, Task<IdentityResult>> change) =>
        scopes.RunAsync(null, async services =>
        {
            var users = services.GetRequiredService<UserManager<User>>();
            var user = await users.FindByIdAsync(id.ToString()) ?? throw new InvalidOperationException("The account went while changing it.");
            return Succeeded(await change(users, user));
        });

    private static bool Succeeded(IdentityResult result) => result.Succeeded
        ? true
        : throw new InvalidOperationException($"The account change failed: {string.Join(", ", result.Errors.Select(error => error.Code))}.");

    /// <summary>Ends the person's open sessions in every tenant through the named procedure (D6.5 (3)), with the action's entry on the platform chain. It follows a saved account change, so a closed tab doesn't stop it.</summary>
    private static Task<int> EndSessionsAsync(BulkAudit bulk, Guid id, string action, TimeProvider time)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return bulk.ExecuteSqlAsync(
            $"EXEC ops.EndUserSessions @UserId = {id}, @EndedAtUtc = {now}",
            new AuditIntent(action, UserEntity, id.ToString("D")),
            CancellationToken.None);
    }

    /// <summary>Runs an Owner change on the tenant login; one that meets another change to the same member is a conflict.</summary>
    private static async Task<(ProblemHttpResult? Refusal, Guid[] Users)> ChangeOwnersAsync(
        TenantLoginScopes scopes, Guid tenantId, Func<IServiceProvider, Task<(ProblemHttpResult? Refusal, Guid[] Users)>> change)
    {
        try
        {
            return await scopes.RunAsync(tenantId, change);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (ApiProblems.For(ErrorCatalogue.Conflict, "This member changed at the same moment. Refresh and try again."), []);
        }
    }

    private static async Task<ProblemHttpResult?> OwnerChangeRefusalAsync(
        DemoDbContext db, Guid tenantId, HttpContext context, CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return DemoBlocked();
        }

        return await FindTenantAsync(db, tenantId, cancellationToken) switch
        {
            null => NoTenant(),
            { IsSeeded: true } => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SeededReason),
            { VisitorId: not null } => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, VisitorsReason),
            _ => null,
        };
    }

    private static Task<Tenant?> FindTenantAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(tenant => tenant.Id == tenantId && tenant.Status != TenantStatus.Deleted, cancellationToken);

    private static async Task<UserAccountResponse?> AccountAsync(DemoDbContext db, Guid id, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var user = await db.Users
            .Where(row => row.Id == id)
            .Select(row => new { row.Id, row.Email, row.IsDemoPersona, row.LockoutEnabled, row.LockoutEnd, row.TwoFactorEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        var rows = await db.Memberships.IgnoreTenantFilter()
            .Where(membership => membership.UserId == id && membership.ArchivedAtUtc == null)
            .Select(membership => new
            {
                membership.Id,
                membership.DisplayName,
                Tenant = db.Tenants.Where(tenant => tenant.Id == membership.TenantId && tenant.Status != TenantStatus.Deleted)
                    .Select(tenant => new { tenant.Id, tenant.Slug, tenant.Name })
                    .FirstOrDefault(),
                Role = db.Roles.IgnoreTenantFilter().IncludeArchived()
                    .Where(role => role.TenantId == membership.TenantId && role.Id == membership.RoleId)
                    .Select(role => new { role.Name, role.SystemKey })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var memberships = rows
            .Where(row => row.Tenant is not null && row.Role is not null)
            .Select(row => new UserMembershipResponse(
                row.Tenant!.Id, row.Tenant.Slug, row.Tenant.Name, row.Id, row.DisplayName, row.Role!.Name, row.Role.SystemKey == SystemRoleKeys.Owner))
            .OrderBy(row => row.TenantName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new UserAccountResponse(
            user.Id,
            user.Email ?? string.Empty,
            user.IsDemoPersona,
            user.LockoutEnabled && user.LockoutEnd > now,
            user.TwoFactorEnabled,
            memberships);
    }

    private static async Task<IReadOnlyList<MemberResponse>> ListMembersAsync(
        DemoDbContext db, Guid tenantId, bool demoOnly, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var nowUtc = now.UtcDateTime;
        var rows = await db.Memberships.IgnoreTenantFilter()
            .Where(membership => membership.TenantId == tenantId && membership.ArchivedAtUtc == null)
            .Join(db.Roles.IgnoreTenantFilter().IncludeArchived(), membership => new { membership.TenantId, Id = membership.RoleId },
                role => new { role.TenantId, role.Id }, (membership, role) => new { membership, role })
            .Select(row => new
            {
                row.membership.Id,
                row.membership.UserId,
                row.membership.DisplayName,
                Role = row.role.Name,
                IsOwner = row.role.SystemKey == SystemRoleKeys.Owner,
                User = db.Users.Where(user => user.Id == row.membership.UserId)
                    .Select(user => new { user.Email, user.IsDemoPersona, user.LockoutEnabled, user.LockoutEnd, user.TwoFactorEnabled })
                    .FirstOrDefault(),
                Invite = db.Invites.IgnoreTenantFilter()
                    .Where(invite => invite.TenantId == tenantId && invite.MembershipId == row.membership.Id
                        && invite.AcceptedAtUtc == null && invite.RevokedAtUtc == null)
                    .OrderByDescending(invite => invite.ExpiresAtUtc)
                    .Select(invite => new { invite.Email, invite.ExpiresAtUtc })
                    .FirstOrDefault(),
            })
            .Where(row => row.UserId != null || row.Invite != null)
            .ToListAsync(cancellationToken);
        return [.. rows
            .Where(row => !demoOnly || row.User is { IsDemoPersona: true })
            .Select(row => new MemberResponse(
                row.Id,
                row.UserId,
                row.DisplayName,
                row.User?.Email ?? row.Invite?.Email,
                row.Role,
                row.IsOwner,
                row.UserId is not null ? MemberStatus.Active : row.Invite!.ExpiresAtUtc > nowUtc ? MemberStatus.Invited : MemberStatus.InviteExpired,
                row.User is { LockoutEnabled: true } user && user.LockoutEnd > now,
                row.User?.TwoFactorEnabled ?? false,
                row.User?.IsDemoPersona ?? false))
            .OrderByDescending(row => row.IsOwner)
            .ThenBy(row => row.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static ProblemHttpResult DemoBlocked() =>
        ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can look up demo accounts but not change people's access.");

    private static ProblemHttpResult NoAccount() => ApiProblems.For(ErrorCatalogue.NotFound, "No account has this email or id.");

    private static ProblemHttpResult NoTenant() => ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");

    private static ProblemHttpResult NoMember() => ApiProblems.For(ErrorCatalogue.NotFound, "No Owner or member here has this id.");
}

/// <summary>Whether a member has joined, has an open invite, or has an invite that ran out.</summary>
public enum MemberStatus
{
    /// <summary>Joined and can sign in.</summary>
    Active,

    /// <summary>Invited, and the link still works.</summary>
    Invited,

    /// <summary>Invited, but the link ran out before they joined.</summary>
    InviteExpired,
}

/// <summary>An account as platform staff see it, with no secrets.</summary>
/// <param name="Id">The account's id.</param>
/// <param name="Email">The account's email.</param>
/// <param name="IsDemoPersona">A shared demo account, which staff can't lock, reset or sign out.</param>
/// <param name="IsLocked">Locked by staff or by failed sign-ins.</param>
/// <param name="MfaEnabled">MFA is on.</param>
/// <param name="Memberships">The tenants the person belongs to.</param>
public sealed record UserAccountResponse(
    Guid Id, string Email, bool IsDemoPersona, bool IsLocked, bool MfaEnabled, IReadOnlyList<UserMembershipResponse> Memberships);

/// <summary>One of an account's memberships.</summary>
/// <param name="TenantId">The tenant's id.</param>
/// <param name="TenantSlug">The tenant's slug.</param>
/// <param name="TenantName">The restaurant's name.</param>
/// <param name="MembershipId">The membership's id.</param>
/// <param name="DisplayName">The name the team sees.</param>
/// <param name="Role">The role's name.</param>
/// <param name="IsOwner">The role is Owner.</param>
public sealed record UserMembershipResponse(
    Guid TenantId, string TenantSlug, string TenantName, Guid MembershipId, string DisplayName, string Role, bool IsOwner);

/// <summary>A tenant's members, Owners first.</summary>
/// <param name="Members">The members.</param>
public sealed record MemberListResponse(IReadOnlyList<MemberResponse> Members);

/// <summary>One member of a tenant.</summary>
/// <param name="MembershipId">The membership's id.</param>
/// <param name="UserId">The account's id; none until they join.</param>
/// <param name="DisplayName">The name the team sees.</param>
/// <param name="Email">The account's email, or the invite's.</param>
/// <param name="Role">The role's name.</param>
/// <param name="IsOwner">The role is Owner.</param>
/// <param name="Status">Joined, invited, or invited with a link that ran out.</param>
/// <param name="IsLocked">The account is locked.</param>
/// <param name="MfaEnabled">The account has MFA on.</param>
/// <param name="IsDemoPersona">A shared demo account.</param>
public sealed record MemberResponse(
    Guid MembershipId,
    Guid? UserId,
    string DisplayName,
    string? Email,
    string Role,
    bool IsOwner,
    MemberStatus Status,
    bool IsLocked,
    bool MfaEnabled,
    bool IsDemoPersona);

/// <summary>Who to invite as an Owner.</summary>
public sealed record OwnerInviteRequest : IValidatableObject
{
    /// <summary>One plain address, with no display name or spaces.</summary>
    [Required, EmailAddress, MaxLength(Invite.MaxEmailLength)]
    public required string Email { get; init; }

    /// <summary>The name the team sees, on one line.</summary>
    [Required, MaxLength(200)]
    public required string DisplayName { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Email is not null && EmailSenders.PlainAddress(Email) is null)
        {
            yield return new ValidationResult("Enter one email address, with no name or spaces.", [nameof(Email)]);
        }

        if (DisplayName is not null && (DisplayName.Any(char.IsControl) || string.IsNullOrWhiteSpace(DisplayName)))
        {
            yield return new ValidationResult("Enter a name on one line.", [nameof(DisplayName)]);
        }
    }
}

/// <summary>Whose ownership moves to whom.</summary>
/// <param name="FromMembershipId">The Owner who becomes a Manager.</param>
/// <param name="ToMembershipId">The member, already joined, who becomes an Owner.</param>
public sealed record OwnershipTransferRequest(Guid FromMembershipId, Guid ToMembershipId);
