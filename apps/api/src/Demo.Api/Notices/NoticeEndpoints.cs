using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Notices;

/// <summary>
/// The restaurant's notices in the back office (D1.2j): each support session that ended, with what it changed. They go
/// with the audit log, so <c>audit.read</c> (the Owner and the Auditor, by default) reads and dismisses them; a support
/// session never holds it.
/// </summary>
internal static class NoticeEndpoints
{
    /// <summary>The most notices, and changes per notice, returned.</summary>
    public const int Limit = 50;

    public static void Map(RouteGroupBuilder backoffice)
    {
        var notices = backoffice.MapGroup("/notices")
            .WithTags("Notices")
            .RequirePermission(Permissions.Audit.Read)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        notices.MapGet("/", ListAsync)
            .NeverCached()
            .WithSummary("This restaurant's notices")
            .WithDescription("The latest 50, newest first: each support session that ended, with who, why, when and how, and up to 50 "
                + "of the changes it made, newest first. Needs audit.read.");
        notices.MapPost("/{id:guid}/read", ReadAsync)
            .WithSummary("Dismiss a notice")
            .WithDescription("Marks it read; marking it again changes nothing. Needs audit.read.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<NoticeListResponse>> ListAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var notices = await db.TenantNotices.AsNoTracking()
            .OrderByDescending(notice => notice.CreatedAtUtc)
            .ThenByDescending(notice => notice.Id)
            .Take(Limit)
            .ToListAsync(cancellationToken);
        var sessionIds = notices.Select(notice => notice.SupportSessionId).ToList();
        var changes = await db.AuditLog.AsNoTracking()
            .Where(entry => entry.SupportSessionId != null && sessionIds.Contains(entry.SupportSessionId.Value)
                && entry.Action != SupportSessions.StartedAction && entry.Action != SupportSessions.EndedAction)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Select(entry => new { SessionId = entry.SupportSessionId!.Value, entry.OccurredAtUtc, entry.Action, entry.EntityType, entry.EntityKey })
            .ToListAsync(cancellationToken);
        var bySession = changes.ToLookup(change => change.SessionId);
        return TypedResults.Ok(new NoticeListResponse([.. notices.Select(notice => new NoticeResponse(
            notice.Id,
            notice.Kind,
            notice.AdminName,
            notice.Reason,
            new DateTimeOffset(notice.StartedAtUtc, TimeSpan.Zero),
            new DateTimeOffset(notice.EndedAtUtc, TimeSpan.Zero),
            SupportSessions.Name(notice.EndedBy),
            notice.ChangesAllowed,
            notice.ReadAtUtc is not null,
            [.. bySession[notice.SupportSessionId].Take(Limit).Select(change => new NoticeChange(
                new DateTimeOffset(change.OccurredAtUtc, TimeSpan.Zero), change.Action, change.EntityType, change.EntityKey))]))]));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ReadAsync(
        Guid id, TenantNoticeReads reads, CancellationToken cancellationToken) =>
        await reads.MarkReadAsync(id, cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.For(ErrorCatalogue.NotFound, "There's no such notice.");
}

/// <summary>The restaurant's notices.</summary>
/// <param name="Notices">Newest first.</param>
public sealed record NoticeListResponse(IReadOnlyList<NoticeResponse> Notices);

/// <summary>A support session that ended.</summary>
/// <param name="Id">The notice.</param>
/// <param name="Kind">What it is about: <c>support_session_ended</c>.</param>
/// <param name="AdminName">The platform staff member who ran the session.</param>
/// <param name="Reason">Why they started it.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="EndedAt">When it ended.</param>
/// <param name="EndedBy">How: <c>manual</c>, <c>time_limit</c>, <c>idle</c> or <c>revoked</c>.</param>
/// <param name="ChangesAllowed">Whether the session was allowed to make changes.</param>
/// <param name="Read">Whether someone has dismissed it.</param>
/// <param name="Changes">What the session did, from the audit log, newest first: up to 50.</param>
public sealed record NoticeResponse(
    Guid Id,
    string Kind,
    string AdminName,
    string Reason,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    string EndedBy,
    bool ChangesAllowed,
    bool Read,
    IReadOnlyList<NoticeChange> Changes);

/// <summary>One audit log entry a support session caused.</summary>
/// <param name="At">When.</param>
/// <param name="Action">What, such as <c>device.renamed</c> or <c>support.write_refused</c>.</param>
/// <param name="EntityType">What it was done to.</param>
/// <param name="EntityKey">Which one.</param>
public sealed record NoticeChange(DateTimeOffset At, string Action, string? EntityType, string? EntityKey);
