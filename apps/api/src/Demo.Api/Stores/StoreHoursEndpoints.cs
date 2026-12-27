using System.Globalization;
using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Stores;

/// <summary>
/// When a store is open each week, and the hour its trading day ends (D12.1). A member changes both in the stores they
/// work in, also in the demo's shared restaurants, since neither is text (D21.1).
/// </summary>
internal static class StoreHoursEndpoints
{
    private const string TimeFormat = "HH:mm";
    private const string NoPermissionReason = "Your role can't change opening hours.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var hours = backoffice.MapGroup("/stores/{storeId:guid}/hours")
            .WithTags("Store hours")
            .RequirePermission(Permissions.Stores.Read)
            .ProducesProblem(StatusCodes.Status404NotFound);
        hours.MapGet("/", GetAsync)
            .ReadsByItself()
            .WithSummary("A store's opening hours and closeout hour")
            .WithDescription("Weekly hours in the store's own time, whether they have it open now, and a closeout hour that is waiting for its first day.");
        hours.MapPut("/", SaveAsync)
            .RequirePermission(Permissions.Stores.HoursWrite)
            .WithSummary("Change a store's opening hours and closeout hour")
            .WithDescription("Replaces the whole week. Needs If-Match with the ETag read. A new closeout hour applies from the next trading day; past sales keep theirs.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Ok<StoreHoursResponse>, ProblemHttpResult>> GetAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await db.StoresOf(member).AsNoTracking().SingleOrDefaultAsync(row => row.Id == storeId, cancellationToken) is not { } store)
        {
            return MemberStores.NotFound();
        }

        var periods = await db.StoreOpeningPeriods.AsNoTracking().Where(period => period.StoreId == storeId).ToListAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(store, periods, member, time, context));
    }

    private static async Task<Results<Ok<StoreHoursResponse>, ValidationProblem, ProblemHttpResult>> SaveAsync(
        Guid storeId,
        StoreHoursRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUntilCommitAsync($"store-hours:{storeId}", cancellationToken);
        if (await db.StoresOf(member).AsTracking().SingleOrDefaultAsync(row => row.Id == storeId, cancellationToken) is not { } store)
        {
            return MemberStores.NotFound();
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the hours' ETag in If-Match.");
        }

        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(store.RowVersion))
        {
            return Stale();
        }

        var (wanted, errors) = Read(storeId, request);
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        store.SetTradingDay(store.TimeZone, request.CloseoutHour!.Value, time.GetUtcNow().UtcDateTime);
        var saved = await db.StoreOpeningPeriods.AsTracking().Where(period => period.StoreId == storeId).ToListAsync(cancellationToken);
        foreach (var period in saved)
        {
            if (wanted.Find(row => row.Day == period.Day && row.OpensAt == period.OpensAt) is { } same)
            {
                period.ClosesAt = same.ClosesAt;
            }
            else
            {
                db.StoreOpeningPeriods.Remove(period);
            }
        }

        db.StoreOpeningPeriods.AddRange(wanted.Where(row => !saved.Exists(period => period.Day == row.Day && period.OpensAt == row.OpensAt)));
        if (db.ChangeTracker.HasChanges())
        {
            // The store's version covers its week too, so it moves when only a period changed.
            db.Entry(store).Property(row => row.UpdatedAtUtc).IsModified = true;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale();
            }
        }

        var response = ToResponse(store, wanted, member, time, context);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    /// <summary>The week in the request, with what is wrong with it by field.</summary>
    private static (List<StoreOpeningPeriod> Periods, Dictionary<string, string[]> Errors) Read(Guid storeId, StoreHoursRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.CloseoutHour is not (>= 0 and <= Store.MaxCloseoutHour))
        {
            errors[nameof(request.CloseoutHour)] = [$"Choose an hour from 0 to {Store.MaxCloseoutHour}."];
        }

        if (request.Periods is null)
        {
            errors[nameof(request.Periods)] = ["Send the store's week; an empty list has it closed every day."];
            return ([], errors);
        }

        var periods = new List<StoreOpeningPeriod>();
        var perDay = new Dictionary<DayOfWeek, int>();
        foreach (var (index, row) in request.Periods.Index())
        {
            var field = $"{nameof(request.Periods)}[{index}]";
            var opens = Time(row?.OpensAt);
            var closes = Time(row?.ClosesAt);
            if (row?.Day is not { } day || !Enum.IsDefined(day))
            {
                errors[$"{field}.{nameof(row.Day)}"] = ["Choose a day."];
                continue;
            }

            if (opens is null)
            {
                errors[$"{field}.{nameof(row.OpensAt)}"] = ["Enter a time such as 11:30."];
            }

            if (closes is null)
            {
                errors[$"{field}.{nameof(row.ClosesAt)}"] = ["Enter a time such as 22:00."];
            }

            perDay[day] = perDay.GetValueOrDefault(day) + 1;
            if (perDay[day] > StoreOpeningPeriod.MaxPerDay)
            {
                errors[$"{field}.{nameof(row.Day)}"] = [$"A day has room for {StoreOpeningPeriod.MaxPerDay} sets of hours."];
            }

            if (opens is not null && closes is not null)
            {
                periods.Add(new StoreOpeningPeriod { StoreId = storeId, Day = day, OpensAt = opens.Value, ClosesAt = closes.Value });
            }
        }

        // Only once every row can be read, so a position is the same in the request and in the list.
        if (errors.Count == 0)
        {
            foreach (var index in OpeningHours.Overlapping(periods))
            {
                errors[$"{nameof(request.Periods)}[{index}].{nameof(StorePeriodRequest.OpensAt)}"] = ["The store is already open then. Change one of the times."];
            }
        }

        return (periods, errors);
    }

    private static TimeOnly? Time(string? text) =>
        TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private static StoreHoursResponse ToResponse(
        Store store, IEnumerable<StoreOpeningPeriod> periods, MemberAccess? member, TimeProvider time, HttpContext context)
    {
        var now = time.GetUtcNow().UtcDateTime;
        List<StoreOpeningPeriod> week = [.. periods.OrderBy(period => ((int)period.Day + 6) % 7).ThenBy(period => period.OpensAt)];
        var readOnlyReason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Stores.HoursWrite) != true ? NoPermissionReason
            : null;
        return new StoreHoursResponse(
            store.Id,
            store.Name,
            store.TimeZone,
            [.. week.Select(period => new StorePeriodResponse(period.Day, Text(period.OpensAt), Text(period.ClosesAt)))],
            OpeningHours.IsOpenAt(week, store.TimeZone, now),
            store.CloseoutHour,
            store.CloseoutChangeAt(now) is { } change ? new CloseoutChangeResponse(change.CurrentHour, change.AppliesOn) : null,
            readOnlyReason is null,
            readOnlyReason,
            ETags.For(store.RowVersion));
    }

    private static string Text(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static ProblemHttpResult Stale() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The store changed since you opened its hours. Reload them and try again.");
}

/// <summary>When a store is open and when its trading day ends.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="TimeZone">The IANA time zone every time here is in.</param>
/// <param name="Periods">When it opens and closes, Monday first; a day without any is closed.</param>
/// <param name="IsOpen">Whether these hours have it open now.</param>
/// <param name="CloseoutHour">The local hour, 0 to 11, that ends a trading day: sales before it count towards the day before.</param>
/// <param name="CloseoutChange">Set while a new closeout hour waits for its first day; null otherwise.</param>
/// <param name="CanChange">Whether you can change these.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside them; null when you can.</param>
/// <param name="Etag">The version to send in If-Match when changing them.</param>
public sealed record StoreHoursResponse(
    Guid StoreId,
    string StoreName,
    string TimeZone,
    IReadOnlyList<StorePeriodResponse> Periods,
    bool IsOpen,
    int CloseoutHour,
    CloseoutChangeResponse? CloseoutChange,
    bool CanChange,
    string? ReadOnlyReason,
    string Etag);

/// <summary>One stretch of the week when a store is open.</summary>
/// <param name="Day">The day it opens.</param>
/// <param name="OpensAt">When it opens, as HH:mm.</param>
/// <param name="ClosesAt">When it closes, as HH:mm. It is the next day when it isn't after the opening time, so equal times are 24 hours.</param>
public sealed record StorePeriodResponse(DayOfWeek Day, string OpensAt, string ClosesAt);

/// <summary>A closeout hour that is saved but doesn't apply yet.</summary>
/// <param name="CurrentHour">The hour that ends today's trading day.</param>
/// <param name="AppliesOn">The first trading day that ends at the new hour.</param>
public sealed record CloseoutChangeResponse(int CurrentHour, DateOnly AppliesOn);

/// <summary>A store's whole week and its closeout hour; send both.</summary>
public sealed record StoreHoursRequest
{
    /// <summary>The local hour, 0 to 11, that ends a trading day. Required.</summary>
    public int? CloseoutHour { get; init; }

    /// <summary>Up to three periods a day, none overlapping. An empty list has the store closed every day. Required.</summary>
    public IReadOnlyList<StorePeriodRequest?>? Periods { get; init; }
}

/// <summary>One stretch of the week when the store is open.</summary>
public sealed record StorePeriodRequest
{
    /// <summary>The day it opens. Required.</summary>
    public DayOfWeek? Day { get; init; }

    /// <summary>When it opens in the store's own time, as HH:mm. Required.</summary>
    public string? OpensAt { get; init; }

    /// <summary>When it closes, as HH:mm: the next day when it isn't after the opening time. Required.</summary>
    public string? ClosesAt { get; init; }
}
