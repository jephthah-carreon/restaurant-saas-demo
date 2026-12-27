using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Notices;

/// <summary>
/// The restaurant's notices in the back office (D1.2j): each support session that ended, with what it changed. They go
/// with the audit log, so <c>audit.read</c> (the Owner and the Auditor, by default) reads and dismisses them; a support
/// session never holds it. Like the audit log, they need every store.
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
            .RequireAllStores()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        notices.MapGet("/", ListAsync)
            .NeverCached()
            .WithSummary("This restaurant's notices")
            .WithDescription("The latest 50, newest first: each support session that ended, with who, why, when and how, and up to 50 "
                + "of the entries it made, newest first, changes before refused attempts. Needs audit.read in every store.");
        notices.MapPost("/{id:guid}/read", ReadAsync)
            .WithSummary("Dismiss a notice")
            .WithDescription("Marks it read; marking it again changes nothing. Needs audit.read in every store.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<NoticeListResponse>> ListAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId;
        var notices = await db.TenantNotices.AsNoTracking()
            .Where(notice => notice.TenantId == tenantId)
            .OrderByDescending(notice => notice.CreatedAtUtc)
            .ThenByDescending(notice => notice.Id)
            .Take(Limit)
            .ToListAsync(cancellationToken);
        var noticeIds = notices.Select(notice => notice.Id).ToList();
        // One query: for each notice, its session's latest entries (a CROSS APPLY over the session index).
        var changes = noticeIds.Count == 0
            ? []
            : await db.TenantNotices.AsNoTracking()
                .Where(notice => notice.TenantId == tenantId && noticeIds.Contains(notice.Id))
                .SelectMany(notice => db.AuditLog
                    .Where(entry => entry.TenantId == tenantId && entry.SupportSessionId == notice.SupportSessionId
                        && entry.Action != SupportSessions.StartedAction && entry.Action != SupportSessions.EndedAction)
                    .OrderBy(entry => entry.Action == SupportVisits.WriteRefusedAction)
                    .ThenByDescending(entry => entry.Seq)
                    .Take(Limit + 1))
                .Select(entry => new ChangeRow(
                    entry.SupportSessionId!.Value, entry.Seq, new DateTimeOffset(entry.OccurredAtUtc, TimeSpan.Zero), entry.Action, entry.EntityType, entry.EntityKey, entry.Reason))
                .ToListAsync(cancellationToken);
        var bySession = changes.ToLookup(change => change.SessionId);
        // A session's "changes allowed" audit entry is the record; the session row may have been read before it was
        // written.
        var sessionIds = notices.Where(notice => !notice.ChangesAllowed).Select(notice => notice.SupportSessionId).ToList();
        var allowed = sessionIds.Count == 0
            ? []
            : (await db.AuditLog.AsNoTracking()
                .Where(entry => entry.TenantId == tenantId && entry.Action == SupportSessions.ChangesAllowedAction
                    && sessionIds.Contains(entry.SupportSessionId!.Value))
                .Select(entry => entry.SupportSessionId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken)).ToHashSet();
        return TypedResults.Ok(new NoticeListResponse([.. notices.Select(notice => new NoticeResponse(
            notice.Id,
            notice.Kind,
            notice.AdminName,
            notice.Reason,
            new DateTimeOffset(notice.StartedAtUtc, TimeSpan.Zero),
            new DateTimeOffset(notice.EndedAtUtc, TimeSpan.Zero),
            SupportSessions.Name(notice.EndedBy),
            notice.ChangesAllowed || allowed.Contains(notice.SupportSessionId),
            notice.ReadAtUtc is not null,
            [.. bySession[notice.SupportSessionId]
                .OrderBy(change => change.Action == SupportVisits.WriteRefusedAction)
                .ThenByDescending(change => change.Seq)
                .Take(Limit)
                .OrderByDescending(change => change.Seq)
                .Select(change => new NoticeChange(change.At, change.Action, change.EntityType, change.EntityKey, change.Reason))],
            bySession[notice.SupportSessionId].Count() > Limit))]));
    }

    private sealed record ChangeRow(
        Guid SessionId, long Seq, DateTimeOffset At, string Action, string? EntityType, string? EntityKey, string? Reason);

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
/// <param name="Changes">What the session did, from the audit log, newest first: up to 50, changes before refused attempts.</param>
/// <param name="MoreChanges">Whether it did more than <paramref name="Changes"/> holds.</param>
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
    IReadOnlyList<NoticeChange> Changes,
    bool MoreChanges);

/// <summary>One audit log entry a support session caused.</summary>
/// <param name="At">When.</param>
/// <param name="Action">What, such as <c>device.renamed</c> or <c>support.write_refused</c>.</param>
/// <param name="EntityType">What it was done to.</param>
/// <param name="EntityKey">Which one.</param>
/// <param name="Reason">Why, where the entry has one, such as the reason for allowing changes.</param>
public sealed record NoticeChange(DateTimeOffset At, string Action, string? EntityType, string? EntityKey, string? Reason);
