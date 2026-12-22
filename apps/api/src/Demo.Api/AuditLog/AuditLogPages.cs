using System.Buffers.Text;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.AuditLog;

/// <summary>Filters and paging for an audit log view (D1.2l). Every filter is optional; they combine with AND.</summary>
public sealed record AuditLogQuery
{
    /// <summary>Only entries by this actor: a membership for staff, a platform user for platform staff.</summary>
    [FromQuery(Name = "actorId"), Description("Only entries by this actor: a membership for staff, a platform user for platform staff.")]
    public Guid? ActorId { get; init; }

    /// <summary>Only entries by this kind of actor, such as <c>staffMember</c> or <c>platformStaff</c>.</summary>
    [FromQuery(Name = "actorType"), Description("Only entries by this kind of actor, such as staffMember or platformStaff.")]
    public string? ActorType { get; init; }

    /// <summary>An action, such as <c>store.updated</c>, or a prefix ending in a dot (<c>support.</c> for every support event).</summary>
    [FromQuery(Name = "action"), Description("An action, such as store.updated, or a prefix ending in a dot (support. for every support event).")]
    public string? Action { get; init; }

    /// <summary>Only entries about this kind of row, such as <c>Store</c>.</summary>
    [FromQuery(Name = "entityType"), Description("Only entries about this kind of row, such as Store.")]
    public string? EntityType { get; init; }

    /// <summary>Only entries about this row; give the entity type with it.</summary>
    [FromQuery(Name = "entityKey"), Description("Only entries about this row; give the entity type with it.")]
    public string? EntityKey { get; init; }

    /// <summary>Only entries made in this support session.</summary>
    [FromQuery(Name = "supportSessionId"), Description("Only entries made in this support session.")]
    public Guid? SupportSessionId { get; init; }

    /// <summary>Entries at or after this time.</summary>
    [FromQuery(Name = "from"), Description("Entries at or after this time.")]
    public DateTimeOffset? From { get; init; }

    /// <summary>Entries before this time.</summary>
    [FromQuery(Name = "to"), Description("Entries before this time.")]
    public DateTimeOffset? To { get; init; }

    /// <summary>The <c>nextCursor</c> of the page before, for the page after it.</summary>
    [FromQuery(Name = "cursor"), Description("The nextCursor of the page before, for the page after it.")]
    public string? Cursor { get; init; }

    /// <summary>Entries a page, 1 to 100; 50 when left out.</summary>
    [FromQuery(Name = "limit"), Description("Entries a page, 1 to 100; 50 when left out.")]
    public int? Limit { get; init; }
}

/// <summary>One page of audit entries, newest first.</summary>
/// <param name="Entries">The entries.</param>
/// <param name="NextCursor">Pass as <c>cursor</c> for the next page; <see langword="null"/> on the last page.</param>
public sealed record AuditLogPageResponse(IReadOnlyList<AuditEntryResponse> Entries, string? NextCursor);

/// <summary>One audit entry. Personal data was recorded as changed, without its values.</summary>
/// <param name="Id">The entry.</param>
/// <param name="TenantId">The restaurant it belongs to; <see langword="null"/> for a platform-only event.</param>
/// <param name="TenantName">The restaurant's name, in the platform view.</param>
/// <param name="At">When it happened.</param>
/// <param name="ActorType">Who acted.</param>
/// <param name="ActorId">Their membership or platform account, where there is one.</param>
/// <param name="ActorName">Their name at the time.</param>
/// <param name="SupportSessionId">The support session it was made in, if any.</param>
/// <param name="Action">What happened, such as <c>store.updated</c>.</param>
/// <param name="EntityType">The kind of row.</param>
/// <param name="EntityKey">Which row.</param>
/// <param name="Changes">The fields' before and after values, or the event's details.</param>
/// <param name="Reason">Why, where the action needs one.</param>
/// <param name="IpAddress">Where the request came from; only in a platform admin's view.</param>
/// <param name="UserAgent">The browser or app; only in a platform admin's view.</param>
/// <param name="TraceId">The request's trace, to find it in the logs.</param>
public sealed record AuditEntryResponse(
    Guid Id,
    Guid? TenantId,
    string? TenantName,
    DateTimeOffset At,
    ActorType ActorType,
    Guid? ActorId,
    string ActorName,
    Guid? SupportSessionId,
    string Action,
    string? EntityType,
    string? EntityKey,
    JsonElement? Changes,
    string? Reason,
    string? IpAddress,
    string? UserAgent,
    string? TraceId);

internal static class AuditLogPages
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    /// <summary>The query's problems by field; empty when it is valid.</summary>
    public static Dictionary<string, string[]> Validate(AuditLogQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        if (query.ActorType is not null && ParseActorType(query.ActorType) is null)
        {
            errors["actorType"] = [$"Use one of {string.Join(", ", Enum.GetNames<ActorType>().Select(JsonNamingPolicy.CamelCase.ConvertName))}."];
        }

        if (query.Limit is < 1 or > MaxLimit)
        {
            errors["limit"] = [$"Ask for 1 to {MaxLimit} entries."];
        }

        if (query.Action is { Length: > AuditLimits.Action })
        {
            errors["action"] = [$"An action is at most {AuditLimits.Action} characters."];
        }

        if (query.EntityType is { Length: > AuditLimits.EntityType })
        {
            errors["entityType"] = [$"An entity type is at most {AuditLimits.EntityType} characters."];
        }

        if (query.EntityKey is { Length: > AuditLimits.EntityKey })
        {
            errors["entityKey"] = [$"An entity key is at most {AuditLimits.EntityKey} characters."];
        }

        if (query.EntityKey is not null && query.EntityType is null)
        {
            errors["entityKey"] = ["Give the entity type with the key."];
        }

        if (query.From is { } from && query.To is { } to && from >= to)
        {
            errors["to"] = ["The end must be after the start."];
        }

        if (query.Cursor is not null && Decode(query.Cursor) is null)
        {
            errors["cursor"] = ["This isn't a cursor from an earlier page."];
        }

        return errors;
    }

    /// <summary>
    /// The page of <paramref name="entries"/> the query asks for, newest first by time then id. Client details (IP
    /// address and user agent) are left out unless <paramref name="showClient"/>.
    /// </summary>
    public static async Task<(List<AuditEntryResponse> Entries, string? NextCursor)> PageAsync(
        IQueryable<AuditLogEntry> entries, AuditLogQuery query, bool showClient, CancellationToken cancellationToken)
    {
        var filtered = Filter(entries, query);
        var limit = query.Limit ?? DefaultLimit;
        var rows = await filtered
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Take(limit + 1)
            .Select(entry => new
            {
                entry.Id,
                entry.TenantId,
                entry.OccurredAtUtc,
                entry.ActorType,
                entry.ActorId,
                entry.ActorName,
                entry.SupportSessionId,
                entry.Action,
                entry.EntityType,
                entry.EntityKey,
                entry.Changes,
                entry.Reason,
                IpAddress = showClient ? entry.IpAddress : null,
                UserAgent = showClient ? entry.UserAgent : null,
                entry.TraceId,
            })
            .ToListAsync(cancellationToken);

        var page = rows.Take(limit).Select(row => new AuditEntryResponse(
            row.Id,
            row.TenantId,
            null,
            new DateTimeOffset(row.OccurredAtUtc, TimeSpan.Zero),
            row.ActorType,
            row.ActorId,
            row.ActorName,
            row.SupportSessionId,
            row.Action,
            row.EntityType,
            row.EntityKey,
            row.Changes is null ? null : JsonElement.Parse(row.Changes),
            row.Reason,
            row.IpAddress,
            row.UserAgent,
            row.TraceId)).ToList();
        var next = rows.Count > limit ? Encode(rows[limit - 1].OccurredAtUtc, rows[limit - 1].Id) : null;
        return (page, next);
    }

    private static IQueryable<AuditLogEntry> Filter(IQueryable<AuditLogEntry> entries, AuditLogQuery query)
    {
        if (query.ActorId is { } actorId)
        {
            entries = entries.Where(entry => entry.ActorId == actorId);
        }

        if (query.ActorType is not null && ParseActorType(query.ActorType) is { } actorType)
        {
            entries = entries.Where(entry => entry.ActorType == actorType);
        }

        if (query.Action is { Length: > 0 } action)
        {
            entries = action.EndsWith('.')
                ? entries.Where(entry => entry.Action.StartsWith(action))
                : entries.Where(entry => entry.Action == action);
        }

        if (query.EntityType is { } entityType)
        {
            entries = entries.Where(entry => entry.EntityType == entityType);
        }

        if (query.EntityKey is { } entityKey)
        {
            entries = entries.Where(entry => entry.EntityKey == entityKey);
        }

        if (query.SupportSessionId is { } sessionId)
        {
            entries = entries.Where(entry => entry.SupportSessionId == sessionId);
        }

        if (query.From is { } from)
        {
            var fromUtc = from.UtcDateTime;
            entries = entries.Where(entry => entry.OccurredAtUtc >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = to.UtcDateTime;
            entries = entries.Where(entry => entry.OccurredAtUtc < toUtc);
        }

        if (query.Cursor is not null && Decode(query.Cursor) is var (at, id))
        {
            entries = entries.Where(entry => entry.OccurredAtUtc < at || (entry.OccurredAtUtc == at && entry.Id.CompareTo(id) < 0));
        }

        return entries;
    }

    private static ActorType? ParseActorType(string value) =>
        Enum.GetNames<ActorType>().FirstOrDefault(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase)) is { } name
            ? Enum.Parse<ActorType>(name)
            : null;

    private static string Encode(DateTime at, Guid id) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{at.Ticks}:{id:N}")));

    private static (DateTime At, Guid Id)? Decode(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split(':');
            return parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && ticks is >= 0 and <= 3155378975999999999
                && Guid.TryParseExact(parts[1], "N", out var id)
                    ? (new DateTime(ticks, DateTimeKind.Utc), id)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
