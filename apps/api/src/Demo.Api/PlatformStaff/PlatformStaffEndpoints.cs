using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Support;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformStaff;

/// <summary>
/// The platform's own staff (D1.2g). There is one platform role, so accounts are listed but not edited; staff can end a
/// colleague's sessions and suspend them. Demo admins see only themselves.
/// </summary>
internal static class PlatformStaffEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        var staff = platform.MapGroup("/staff")
            .WithTags("Platform staff")
            .RequirePlatformStaff();

        staff.MapGet("/", ListAsync)
            .WithSummary("Platform staff")
            .WithDescription("Every staff account by name, without the demo's temporary admins. A demo admin gets only their own account.");
        staff.MapPost("/{id:guid}/sign-out", SignOutAsync)
            .RequireRecentMfa()
            .WithSummary("End a staff member's sessions")
            .WithDescription("Every admin session they have ends within 5 minutes, and any support session at once. They can sign in again. Needs MFA in the last 5 minutes.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        staff.MapPost("/{id:guid}/suspend", SuspendAsync)
            .RequireRecentMfa()
            .WithSummary("Suspend a staff member")
            .WithDescription("They can't sign in until unsuspended, their admin sessions end within 5 minutes and any support session ends at once. Needs MFA in the last 5 minutes. "
                + "Nobody can suspend themselves. Suspending a suspended account changes nothing.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        staff.MapPost("/{id:guid}/unsuspend", UnsuspendAsync)
            .RequireRecentMfa()
            .WithSummary("Let a suspended staff member sign in again")
            .WithDescription("Needs MFA in the last 5 minutes. On an account that isn't suspended it changes nothing.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<StaffListResponse>> ListAsync(
        DemoDbContext db, UserManager<PlatformUser> users, HttpContext context, CancellationToken cancellationToken)
    {
        var me = Me(users, context);
        var accounts = db.Set<PlatformUser>().AsNoTracking();
        var staff = await (PlatformSession.IsDemo(context.User) ? accounts.Where(user => user.Id == me) : accounts.Where(user => !user.IsDemo))
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Id)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new StaffListResponse([.. staff.Select(user => Respond(user, me))]));
    }

    private static Task<Results<Ok<StaffMemberResponse>, UnauthorizedHttpResult, ProblemHttpResult>> SignOutAsync(
        Guid id, SignInManager<PlatformUser> signIn, SupportSessions support, IAuditWriter audit, SignInAttemptLock attemptLock, DemoDbContext db, HttpContext context) =>
        ChangeAsync(id, "platform.signed_out_by_staff", ownAccount: true, _ => true, signIn, support, audit, attemptLock, db, context);

    private static Task<Results<Ok<StaffMemberResponse>, UnauthorizedHttpResult, ProblemHttpResult>> SuspendAsync(
        Guid id, SignInManager<PlatformUser> signIn, SupportSessions support, IAuditWriter audit, SignInAttemptLock attemptLock, DemoDbContext db, HttpContext context) =>
        ChangeAsync(id, "platform.staff_suspended", ownAccount: false, user =>
        {
            if (user.IsSuspended)
            {
                return false;
            }

            user.LockoutEnabled = true;
            user.LockoutEnd = User.StaffLockEnd;
            return true;
        }, signIn, support, audit, attemptLock, db, context);

    private static Task<Results<Ok<StaffMemberResponse>, UnauthorizedHttpResult, ProblemHttpResult>> UnsuspendAsync(
        Guid id, SignInManager<PlatformUser> signIn, SupportSessions support, IAuditWriter audit, SignInAttemptLock attemptLock, DemoDbContext db, HttpContext context) =>
        ChangeAsync(id, "platform.staff_unsuspended", ownAccount: false, user =>
        {
            if (!user.IsSuspended)
            {
                return false;
            }

            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            return true;
        }, signIn, support, audit, attemptLock, db, context);

    /// <summary>
    /// Changes an account and its security stamp, which ends its sessions, and ends any support session it has, with the audit
    /// entries in the same save. A change
    /// that returns <see langword="false"/> had nothing to do.
    /// </summary>
    private static async Task<Results<Ok<StaffMemberResponse>, UnauthorizedHttpResult, ProblemHttpResult>> ChangeAsync(
        Guid id,
        string action,
        bool ownAccount,
        Func<PlatformUser, bool> change,
        SignInManager<PlatformUser> signIn,
        SupportSessions support,
        IAuditWriter audit,
        SignInAttemptLock attemptLock,
        DemoDbContext db,
        HttpContext context)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can't change platform staff.");
        }

        // Sessions are checked every 5 minutes; someone just suspended must not use that time to suspend a colleague.
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } caller)
        {
            return TypedResults.Unauthorized();
        }

        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.StaffChange, context.RequestAborted);
        // Read again: the change before this one may have suspended the caller.
        await db.Entry(caller).ReloadAsync(context.RequestAborted);
        if (await signIn.ValidateSecurityStampAsync(context.User) is null)
        {
            return TypedResults.Unauthorized();
        }

        var users = signIn.UserManager;
        var me = Me(users, context);
        if (!ownAccount && id == me)
        {
            return ApiProblems.For(ErrorCatalogue.StaffOwnAccount, "You can't suspend or unsuspend your own account. Ask a colleague.");
        }

        if (await users.FindByIdAsync(id.ToString()) is not { IsDemo: false } user)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "There's no such staff member.");
        }

        if (change(user))
        {
            audit.Record(new AuditIntent(action, PlatformAudit.EntityType, id.ToString("D")));
            await support.EndAllAsync(
                support.NotEnded.Where(session => session.PlatformUserId == id),
                id == me ? SupportSessionEnd.Manual : SupportSessionEnd.Revoked,
                context.RequestAborted);
            if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
            {
                return ApiProblems.For(ErrorCatalogue.Conflict, "The account changed at the same time. Try again.");
            }
        }

        return TypedResults.Ok(Respond(user, me));
    }

    private static Guid Me(UserManager<PlatformUser> users, HttpContext context) => Guid.Parse(users.GetUserId(context.User)!);

    private static StaffMemberResponse Respond(PlatformUser user, Guid me) =>
        new(user.Id, user.DisplayName, user.Email ?? string.Empty, user.TwoFactorEnabled, user.IsSuspended, user.Id == me);
}

/// <summary>Platform staff.</summary>
/// <param name="Staff">Each account, by name.</param>
public sealed record StaffListResponse(IReadOnlyList<StaffMemberResponse> Staff);

/// <summary>A member of platform staff.</summary>
/// <param name="Id">The account.</param>
/// <param name="DisplayName">Their name.</param>
/// <param name="Email">Their email.</param>
/// <param name="MfaEnabled">Whether MFA is set up; until then they can only set it up.</param>
/// <param name="IsSuspended">Whether a colleague has suspended them.</param>
/// <param name="IsYou">Whether this is the signed-in person.</param>
public sealed record StaffMemberResponse(Guid Id, string DisplayName, string Email, bool MfaEnabled, bool IsSuspended, bool IsYou);
