using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformTenants;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformSupport;

/// <summary>
/// Support sessions as the admin app sees them (D1.2i–D1.2k): starting one, the open ones, and ending your own or a
/// colleague's. Demo admins start them only in the demo's shared restaurants and see only their own.
/// </summary>
internal static class SupportSessionEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        var sessions = platform.MapGroup("/support-sessions")
            .WithTags("Support sessions")
            .RequirePlatformStaff();

        sessions.MapGet("/", ListAsync)
            .WithSummary("Open support sessions")
            .WithDescription("Every admin's open sessions, oldest first. A demo admin gets only their own.");
        sessions.MapPost("/", StartAsync)
            .RequireRecentMfa()
            .WithSummary("Start a support session in a tenant")
            .WithDescription("Needs a reason, which the tenant sees in its audit log, and MFA in the last 5 minutes. It lasts at most 60 minutes, "
                + "or 15 without use, and an admin has one at a time. Demo admins can start one only in the demo's shared restaurants.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        sessions.MapPost("/{id:guid}/end", EndAsync)
            .WithSummary("End a support session")
            .WithDescription("Your own or a colleague's; it stops working at once. Ending a session that has ended changes nothing.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        sessions.MapPost("/{id:guid}/allow-changes", AllowChangesAsync)
            .RequireRecentMfa()
            .WithSummary("Allow your support session to make changes")
            .WithDescription("Needs a reason, which the tenant sees in its audit log, and MFA in the last 5 minutes. For the rest of the session "
                + "it may make the changes the Platform Support set covers; the rest stays refused. Asking again changes nothing. 404 unless "
                + "the session is yours and open.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        sessions.MapPost("/{id:guid}/handoff", HandoffAsync)
            .NeverCached()
            .WithSummary("Open your support session in the tenant's back office")
            .WithDescription("A link to the tenant's back office with a code that signs this browser in to your open session there. "
                + "The code works once, for 60 seconds; asking again replaces it. 404 unless the session is yours and open.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<SupportHandoffResponse>, UnauthorizedHttpResult, ProblemHttpResult>> HandoffAsync(
        Guid id,
        DemoDbContext db,
        SupportSessions support,
        SignInManager<PlatformUser> signIn,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } me)
        {
            return TypedResults.Unauthorized();
        }

        var session = await support.Open().SingleOrDefaultAsync(row => row.Id == id && row.PlatformUserId == me.Id, cancellationToken);
        var host = session is null
            ? null
            : await db.TenantHosts
                .Where(row => row.TenantId == session.TenantId && row.IsPrimary)
                .Select(row => row.Host)
                .FirstOrDefaultAsync(cancellationToken);
        if (session is null || host is null)
        {
            return NoOpenSession();
        }

        var code = support.IssueHandoff(session);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return NoOpenSession();
        }

        return TypedResults.Ok(new SupportHandoffResponse($"https://{host}/manage/support#code={code}"));
    }

    private static async Task<Results<NoContent, ValidationProblem, UnauthorizedHttpResult, ProblemHttpResult>> AllowChangesAsync(
        Guid id,
        AllowSupportChangesRequest request,
        DemoDbContext db,
        SupportSessions support,
        SignInManager<PlatformUser> signIn,
        ITextFilter filter,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } me)
        {
            return TypedResults.Unauthorized();
        }

        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is 0 or > SupportSession.MaxReasonLength)
        {
            return ReasonProblem($"Enter a reason of up to {SupportSession.MaxReasonLength} characters.");
        }

        var tenant = await support.Open()
            .Where(row => row.Id == id && row.PlatformUserId == me.Id)
            .Join(db.Tenants, row => row.TenantId, row => row.Id, (_, row) => new { row.Id, row.IsSeeded })
            .SingleOrDefaultAsync(cancellationToken);
        if (tenant is null)
        {
            return NoOpenSession();
        }

        if (tenant.IsSeeded)
        {
            (reason, var error) = SharedText.Check(filter, reason, "a reason");
            if (error is not null)
            {
                return ReasonProblem(error);
            }
        }

        // Two "allow changes" at once take turns on the tenant's support lock, so the second finds it done and records
        // nothing. Ending the session takes no part in this: an end that wins makes this save fail on EndedAtUtc.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await support.LockTenantAsync(tenant.Id, cancellationToken);
        var session = await support.Open().SingleOrDefaultAsync(row => row.Id == id && row.PlatformUserId == me.Id, cancellationToken);
        if (session is null)
        {
            return NoOpenSession();
        }

        if (support.AllowChanges(session, reason))
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return NoOpenSession();
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static ValidationProblem ReasonProblem(string message) =>
        ApiProblems.Validation(new Dictionary<string, string[]> { [nameof(StartSupportSessionRequest.Reason)] = [message] });

    private static ProblemHttpResult NoOpenSession() =>
        ApiProblems.For(ErrorCatalogue.NotFound, "You have no open support session with that id.");

    private static async Task<Ok<SupportSessionListResponse>> ListAsync(
        DemoDbContext db, SupportSessions support, UserManager<PlatformUser> users, HttpContext context, CancellationToken cancellationToken)
    {
        var me = Guid.Parse(users.GetUserId(context.User)!);
        var open = support.Open();
        if (PlatformSession.IsDemo(context.User))
        {
            open = open.Where(session => session.PlatformUserId == me);
        }

        var rows = await (
            from session in open.AsNoTracking()
            join tenant in db.Tenants on session.TenantId equals tenant.Id
            join admin in db.Set<PlatformUser>() on session.PlatformUserId equals admin.Id
            orderby session.StartedAtUtc, session.Id
            select new { Session = session, Tenant = tenant, Admin = admin.DisplayName })
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new SupportSessionListResponse([.. rows.Select(row => Respond(row.Session, row.Tenant, row.Admin, me))]));
    }

    private static async Task<Results<Created<SupportSessionResponse>, ValidationProblem, UnauthorizedHttpResult, ProblemHttpResult>> StartAsync(
        StartSupportSessionRequest request,
        DemoDbContext db,
        SupportSessions support,
        SignInManager<PlatformUser> signIn,
        ITextFilter filter,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        // Sessions are checked every 5 minutes; someone just suspended must not use that time to enter a tenant.
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } me)
        {
            return TypedResults.Unauthorized();
        }

        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is 0 or > SupportSession.MaxReasonLength)
        {
            return ReasonProblem($"Enter a reason of up to {SupportSession.MaxReasonLength} characters.");
        }

        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == request.TenantId && row.Status != TenantStatus.Deleted, cancellationToken);
        if (tenant is null || (PlatformSession.IsDemo(context.User) && tenant.VisitorId is { } visitor && visitor != me.Id))
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "There's no such tenant.");
        }

        if (tenant.VisitorId is not null)
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "This is a visitor's own restaurant, which only they can open.");
        }

        if (PlatformSession.IsDemo(context.User) && !tenant.IsSeeded)
        {
            return ApiProblems.For(
                ErrorCatalogue.DemoActionBlocked, "Demo admins can start support sessions only in the demo's shared restaurants.");
        }

        if (await OwnDatabaseFilter.HasOwnDatabaseAsync(db, tenant.Id, cancellationToken))
        {
            return OwnDatabaseFilter.Refusal();
        }

        if (tenant.IsSeeded)
        {
            (reason, var error) = SharedText.Check(filter, reason, "a reason");
            if (error is not null)
            {
                return ReasonProblem(error);
            }
        }

        if (tenant.Status != TenantStatus.Active)
        {
            return Suspended();
        }

        if (await support.Open().AnyAsync(session => session.PlatformUserId == me.Id, cancellationToken))
        {
            return AlreadyOpen();
        }

        SupportSession started;
        try
        {
            // One past its limit holds the admin's only place until its end is written, so that goes in first.
            await support.EndAllAsync(
                support.PastLimit().Where(session => session.PlatformUserId == me.Id), SupportSessionEnd.TimeLimit, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (await support.LockTenantAsync(tenant.Id, cancellationToken) != TenantStatus.Active)
            {
                return Suspended();
            }

            started = support.Start(me.Id, tenant.Id, reason);
            // Saves the session and a new concurrency stamp on the account together, so of this and a suspension at the
            // same moment only one goes through.
            if (!(await signIn.UserManager.UpdateAsync(me)).Succeeded)
            {
                return Changed();
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return AlreadyOpen();
        }

        return TypedResults.Created((string?)null, Respond(started, tenant, me.DisplayName, me.Id));
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, ProblemHttpResult>> EndAsync(
        Guid id,
        DemoDbContext db,
        SupportSessions support,
        SignInManager<PlatformUser> signIn,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } me)
        {
            return TypedResults.Unauthorized();
        }

        var session = await db.SupportSessions.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (session is null || (session.PlatformUserId != me.Id && PlatformSession.IsDemo(context.User)))
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "There's no such support session.");
        }

        if (session.EndedAtUtc is null)
        {
            support.End(session, session.PlatformUserId == me.Id ? SupportSessionEnd.Manual : SupportSessionEnd.Revoked);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else ended it in the same moment.
            }
        }

        return TypedResults.NoContent();
    }

    private static ProblemHttpResult AlreadyOpen() =>
        ApiProblems.For(ErrorCatalogue.SupportSessionActive, "You already have a support session open. End it before you start another.");

    private static ProblemHttpResult Suspended() =>
        ApiProblems.For(ErrorCatalogue.Conflict, "This tenant is suspended, so its back office isn't running. Reactivate it first.");

    private static ProblemHttpResult Changed() =>
        ApiProblems.For(ErrorCatalogue.Conflict, "Your account changed at the same time. Try again.");

    private static SupportSessionResponse Respond(SupportSession session, Tenant tenant, string adminName, Guid me) => new(
        session.Id,
        session.TenantId,
        tenant.Name,
        tenant.IsSeeded,
        adminName,
        session.PlatformUserId == me,
        session.Reason,
        new DateTimeOffset(session.StartedAtUtc, TimeSpan.Zero),
        new DateTimeOffset(session.ExpiresAtUtc, TimeSpan.Zero),
        session.ChangesAllowedAtUtc is not null);
}

/// <summary>A support session to start.</summary>
public sealed record StartSupportSessionRequest
{
    /// <summary>The tenant to help.</summary>
    public required Guid TenantId { get; init; }

    /// <summary>Why, such as a ticket number: up to 500 characters. The tenant sees it. In a shared demo restaurant, where other visitors see it too: up to 40, without links, contact details, markup or bad language.</summary>
    public required string Reason { get; init; }
}

/// <summary>Why a support session needs to make changes.</summary>
public sealed record AllowSupportChangesRequest
{
    /// <summary>The same rule as for starting a session. The tenant sees it.</summary>
    public required string Reason { get; init; }
}

/// <summary>A one-time link into the tenant's back office.</summary>
/// <param name="Url">Open it within 60 seconds; the code is in the fragment, so it doesn't reach server logs.</param>
public sealed record SupportHandoffResponse(string Url);

/// <summary>Open support sessions.</summary>
/// <param name="Sessions">Each session, oldest first.</param>
public sealed record SupportSessionListResponse(IReadOnlyList<SupportSessionResponse> Sessions);

/// <summary>An open support session.</summary>
/// <param name="Id">The session.</param>
/// <param name="TenantId">The tenant it is in.</param>
/// <param name="TenantName">The tenant's name.</param>
/// <param name="IsTenantSeeded">Whether it is one of the demo's shared restaurants, where a reason is short and filtered.</param>
/// <param name="AdminName">Who started it.</param>
/// <param name="IsYours">Whether the signed-in person started it.</param>
/// <param name="Reason">Why, in their words.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="ExpiresAt">When it ends however active it stays; it also ends after 15 minutes without use.</param>
/// <param name="ChangesAllowed">Whether its admin has allowed it to make changes.</param>
public sealed record SupportSessionResponse(
    Guid Id,
    Guid TenantId,
    string TenantName,
    bool IsTenantSeeded,
    string AdminName,
    bool IsYours,
    string Reason,
    DateTimeOffset StartedAt,
    DateTimeOffset ExpiresAt,
    bool ChangesAllowed);
