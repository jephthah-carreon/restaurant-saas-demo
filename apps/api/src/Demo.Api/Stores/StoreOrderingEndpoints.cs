using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Stores;

/// <summary>
/// Which orders a store takes, and how fast it makes them (D1.12a). Whoever sets its hours sets these, also in the
/// demo's shared restaurants, since none is text (D21.1).
/// </summary>
internal static class StoreOrderingEndpoints
{
    private const string NoPermissionReason = "Your role can't change ordering settings.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var ordering = backoffice.MapGroup("/stores/{storeId:guid}/ordering")
            .WithTags("Store ordering")
            .RequirePermission(Permissions.Stores.Read)
            .ProducesProblem(StatusCodes.Status404NotFound);
        ordering.MapGet("/", GetAsync)
            .WithSummary("A store's ordering settings")
            .WithDescription("Which orders the store takes from the storefront, the POS and kiosks, how long one takes to make, and its pickup slots.");
        ordering.MapPut("/", SaveAsync)
            .RequirePermission(Permissions.Stores.HoursWrite)
            .WithSummary("Change a store's ordering settings")
            .WithDescription("Replaces all of them. Needs If-Match with the ETag read. Orders already placed aren't affected.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Ok<StoreOrderingResponse>, ProblemHttpResult>> GetAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is not { } storeName)
        {
            return MemberStores.NotFound();
        }

        var settings = await db.StoreOrderingSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == storeId, cancellationToken);
        return TypedResults.Ok(ToResponse(storeName, settings ?? StoreOrderingSettings.Default(storeId), member, context));
    }

    private static async Task<Results<Ok<StoreOrderingResponse>, ValidationProblem, ProblemHttpResult>> SaveAsync(
        Guid storeId, StoreOrderingRequest request, DemoDbContext db, IMemberAccessProvider members, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUntilCommitAsync($"store-ordering:{storeId}", cancellationToken);
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is not { } storeName)
        {
            return MemberStores.NotFound();
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the ordering settings' ETag in If-Match.");
        }

        var settings = await db.StoreOrderingSettings.AsTracking().SingleOrDefaultAsync(row => row.StoreId == storeId, cancellationToken);
        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(Version(settings)))
        {
            return Stale();
        }

        if (Problems(request) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (settings is null)
        {
            settings = StoreOrderingSettings.Default(storeId);
            db.StoreOrderingSettings.Add(settings);
        }

        settings.WebPickup = request.WebPickup!.Value;
        settings.WebScheduledPickup = request.WebScheduledPickup!.Value;
        settings.WebDelivery = request.WebDelivery!.Value;
        settings.WebTable = request.WebTable!.Value;
        settings.PosDineIn = request.PosDineIn!.Value;
        settings.PosPickup = request.PosPickup!.Value;
        settings.KioskDineIn = request.KioskDineIn!.Value;
        settings.KioskPickup = request.KioskPickup!.Value;
        settings.PrepMinutes = request.PrepMinutes!.Value;
        settings.SlotMinutes = request.SlotMinutes!.Value;
        settings.OrdersPerSlot = request.OrdersPerSlot!.Value;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        var response = ToResponse(storeName, settings, member, context);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static Task<string?> StoreNameAsync(DemoDbContext db, MemberAccess? member, Guid storeId, CancellationToken cancellationToken) =>
        db.StoresOf(member).Where(store => store.Id == storeId).Select(store => store.Name).SingleOrDefaultAsync(cancellationToken);

    private static Dictionary<string, string[]> Problems(StoreOrderingRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        Switch(request.WebPickup, nameof(request.WebPickup), "the storefront takes pickup orders");
        Switch(request.WebScheduledPickup, nameof(request.WebScheduledPickup), "customers can choose a pickup time");
        Switch(request.WebDelivery, nameof(request.WebDelivery), "the storefront takes delivery orders");
        Switch(request.WebTable, nameof(request.WebTable), "guests can order from their table");
        Switch(request.PosDineIn, nameof(request.PosDineIn), "the POS takes dine-in orders");
        Switch(request.PosPickup, nameof(request.PosPickup), "the POS takes takeaway orders");
        Switch(request.KioskDineIn, nameof(request.KioskDineIn), "kiosks take dine-in orders");
        Switch(request.KioskPickup, nameof(request.KioskPickup), "kiosks take takeaway orders");
        if (request is { WebPickup: false, WebScheduledPickup: true })
        {
            errors[nameof(request.WebScheduledPickup)] = ["Customers can choose a pickup time only while the storefront takes pickup orders."];
        }

        if (request.PrepMinutes is not (>= StoreOrderingSettings.MinPrepMinutes and <= StoreOrderingSettings.MaxPrepMinutes))
        {
            errors[nameof(request.PrepMinutes)] = [$"Enter from {StoreOrderingSettings.MinPrepMinutes} to {StoreOrderingSettings.MaxPrepMinutes} minutes."];
        }

        if (request.SlotMinutes is not { } slot || !StoreOrderingSettings.SlotLengths.Contains(slot))
        {
            errors[nameof(request.SlotMinutes)] = [$"Choose {string.Join(", ", StoreOrderingSettings.SlotLengths.SkipLast(1))} or {StoreOrderingSettings.SlotLengths[^1]} minutes."];
        }

        if (request.OrdersPerSlot is not (>= 1 and <= StoreOrderingSettings.MaxOrdersPerSlot))
        {
            errors[nameof(request.OrdersPerSlot)] = [$"Enter from 1 to {StoreOrderingSettings.MaxOrdersPerSlot} orders."];
        }

        return errors;

        void Switch(bool? value, string field, string what)
        {
            if (value is null)
            {
                errors[field] = [$"Choose whether {what}."];
            }
        }
    }

    private static StoreOrderingResponse ToResponse(string storeName, StoreOrderingSettings settings, MemberAccess? member, HttpContext context)
    {
        var readOnlyReason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Stores.HoursWrite) != true ? NoPermissionReason
            : null;
        return new StoreOrderingResponse(
            settings.StoreId,
            storeName,
            settings.WebPickup,
            settings.WebScheduledPickup,
            settings.WebDelivery,
            settings.WebTable,
            settings.PosDineIn,
            settings.PosPickup,
            settings.KioskDineIn,
            settings.KioskPickup,
            settings.PrepMinutes,
            settings.SlotMinutes,
            settings.OrdersPerSlot,
            readOnlyReason is null,
            readOnlyReason,
            ETags.For(Version(settings)));
    }

    /// <summary>The settings' version; the defaults of a store without a row have version zero.</summary>
    private static byte[] Version(StoreOrderingSettings? settings) => settings is { RowVersion.Length: > 0 } ? settings.RowVersion : new byte[8];

    private static ProblemHttpResult Stale() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The ordering settings changed since you opened them. Reload them and try again.");
}

/// <summary>Which orders a store takes, and how fast it makes them.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="WebPickup">The storefront takes pickup orders for as soon as possible.</param>
/// <param name="WebScheduledPickup">Storefront customers can choose a pickup time.</param>
/// <param name="WebDelivery">The storefront takes delivery orders.</param>
/// <param name="WebTable">Guests can order from their table with its QR code.</param>
/// <param name="PosDineIn">The POS takes dine-in orders.</param>
/// <param name="PosPickup">The POS takes takeaway orders.</param>
/// <param name="KioskDineIn">Kiosks take dine-in orders.</param>
/// <param name="KioskPickup">Kiosks take takeaway orders.</param>
/// <param name="PrepMinutes">How long an order takes to make.</param>
/// <param name="SlotMinutes">The length of a pickup slot.</param>
/// <param name="OrdersPerSlot">How many scheduled orders one slot takes.</param>
/// <param name="CanChange">Whether you can change these.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside them; null when you can.</param>
/// <param name="Etag">The version to send in If-Match when changing them.</param>
public sealed record StoreOrderingResponse(
    Guid StoreId,
    string StoreName,
    bool WebPickup,
    bool WebScheduledPickup,
    bool WebDelivery,
    bool WebTable,
    bool PosDineIn,
    bool PosPickup,
    bool KioskDineIn,
    bool KioskPickup,
    int PrepMinutes,
    int SlotMinutes,
    int OrdersPerSlot,
    bool CanChange,
    string? ReadOnlyReason,
    string Etag);

/// <summary>All of a store's ordering settings; every one is required.</summary>
public sealed record StoreOrderingRequest
{
    /// <summary>The storefront takes pickup orders for as soon as possible.</summary>
    public bool? WebPickup { get; init; }

    /// <summary>Storefront customers can choose a pickup time. Only while <see cref="WebPickup"/> is on.</summary>
    public bool? WebScheduledPickup { get; init; }

    /// <summary>The storefront takes delivery orders.</summary>
    public bool? WebDelivery { get; init; }

    /// <summary>Guests can order from their table with its QR code.</summary>
    public bool? WebTable { get; init; }

    /// <summary>The POS takes dine-in orders.</summary>
    public bool? PosDineIn { get; init; }

    /// <summary>The POS takes takeaway orders.</summary>
    public bool? PosPickup { get; init; }

    /// <summary>Kiosks take dine-in orders.</summary>
    public bool? KioskDineIn { get; init; }

    /// <summary>Kiosks take takeaway orders.</summary>
    public bool? KioskPickup { get; init; }

    /// <summary>How long an order takes to make, from 5 to 120 minutes.</summary>
    public int? PrepMinutes { get; init; }

    /// <summary>The length of a pickup slot: 10, 15, 20, 30 or 60 minutes.</summary>
    public int? SlotMinutes { get; init; }

    /// <summary>How many scheduled orders one slot takes, from 1 to 100.</summary>
    public int? OrdersPerSlot { get; init; }
}
