using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Data;
using Demo.Data.Customers;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Settings;

/// <summary>How long the restaurant keeps its customers' details on orders (D9.5 (5)). A job empties the older ones.</summary>
internal static class CustomerDetailsSettingsEndpoints
{
    private const string NoPermissionReason = "Your role can't change how long customer details are kept.";
    private const string SomeStoresReason = "This covers every store, and you work in only some of them.";
    private const string SharedTenantReason = "This is a demo restaurant that visitors share, so this can't be changed.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var settings = backoffice.MapGroup("/settings/customer-details")
            .WithTags("Settings")
            .RequirePermission(Permissions.Settings.Read);

        settings.MapGet("/", GetAsync)
            .WithSummary("How long customer details are kept")
            .WithDescription("How many days after an order was placed its customer's details are emptied, and whether you can change that.");
        settings.MapGet("/preview", PreviewAsync)
            .WithSummary("What keeping customer details for so long would empty")
            .WithDescription("Counts the finished orders that are older already, which go within the hour once it is saved, and says when the next one goes.")
            .ProducesValidationProblem();
        settings.MapPut("/", SaveAsync)
            .RequirePermission(Permissions.Settings.Write)
            .RequireAllStores()
            .WithSummary("Change how long customer details are kept")
            .WithDescription("Null keeps them. Otherwise a job empties older finished orders, and the customers with no other orders, as erasing a customer does. "
                + "That can't be undone. Needs If-Match with the ETag read. Read-only in a shared demo restaurant.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Ok<CustomerDetailsSettingsResponse>> GetAsync(
        DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        var reason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Settings.Write) != true ? NoPermissionReason
            : !member.Stores.AllStores ? SomeStoresReason
            : await IsSharedAsync(db, tenant, cancellationToken) ? SharedTenantReason
            : null;
        return TypedResults.Ok(ToResponse(await db.TenantSettings.SingleOrDefaultAsync(cancellationToken), reason));
    }

    private static async Task<Results<Ok<CustomerDetailsPreviewResponse>, ValidationProblem>> PreviewAsync(
        int keepDays, DemoDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (Problems(keepDays) is { } errors)
        {
            return ApiProblems.Validation(errors);
        }

        var until = timeProvider.GetUtcNow().UtcDateTime.AddDays(-keepDays);
        var orders = await CustomerErasing.WithDetails(db.Orders, until).CountAsync(cancellationToken);
        var next = await db.Orders
            .Where(order => order.DetailsErasedAtUtc == null && order.PlacedAtUtc > until)
            .MinAsync(order => (DateTime?)order.PlacedAtUtc, cancellationToken);
        return TypedResults.Ok(new CustomerDetailsPreviewResponse(orders, Utc(until), next is { } placed ? Utc(placed.AddDays(keepDays)) : null));
    }

    private static async Task<Results<Ok<CustomerDetailsSettingsResponse>, ValidationProblem, ProblemHttpResult>> SaveAsync(
        CustomerDetailsSettingsRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        if (await IsSharedAsync(db, tenant, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedTenantReason);
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the setting's ETag in If-Match.");
        }

        var settings = await db.TenantSettings.AsTracking().SingleOrDefaultAsync(cancellationToken);
        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(Version(settings)))
        {
            return Stale();
        }

        if (request.KeepDays is { } days && Problems(days) is { } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (settings is null)
        {
            settings = new TenantSettings();
            db.TenantSettings.Add(settings);
        }

        settings.KeepOrderDetailsDays = request.KeepDays;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Stale();
        }

        var response = ToResponse(settings, null);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    /// <summary>A visitor's own restaurant can try it; the ones everybody shares would lose their customers.</summary>
    private static Task<bool> IsSharedAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken) =>
        db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken);

    private static Dictionary<string, string[]>? Problems(int keepDays) =>
        keepDays is >= TenantSettings.MinKeepOrderDetailsDays and <= TenantSettings.MaxKeepOrderDetailsDays
            ? null
            : new() { ["keepDays"] = [$"Enter from {TenantSettings.MinKeepOrderDetailsDays} to {TenantSettings.MaxKeepOrderDetailsDays} days."] };

    private static CustomerDetailsSettingsResponse ToResponse(TenantSettings? settings, string? readOnlyReason) =>
        new(settings?.KeepOrderDetailsDays, readOnlyReason is null, readOnlyReason, ETags.For(Version(settings)));

    /// <summary>The version of a restaurant without a settings row is zero.</summary>
    private static byte[] Version(TenantSettings? settings) => settings is { RowVersion.Length: > 0 } ? settings.RowVersion : new byte[8];

    private static DateTimeOffset Utc(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

    private static ProblemHttpResult Stale() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The restaurant's settings changed since you opened this. Reload and try again.");
}

/// <summary>How long the restaurant keeps its customers' details on orders.</summary>
/// <param name="KeepDays">How many days after an order was placed its customer's details are emptied; null keeps them.</param>
/// <param name="CanChange">Whether you can change it.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside it; null when you can.</param>
/// <param name="Etag">The version to send in If-Match when changing it.</param>
public sealed record CustomerDetailsSettingsResponse(int? KeepDays, bool CanChange, string? ReadOnlyReason, string Etag);

/// <summary>What keeping customer details for so many days would empty.</summary>
/// <param name="Orders">The finished orders that are older already.</param>
/// <param name="PlacedBefore">They were placed before this.</param>
/// <param name="NextAt">When the next order's details go; null when there is no newer order.</param>
public sealed record CustomerDetailsPreviewResponse(int Orders, DateTimeOffset PlacedBefore, DateTimeOffset? NextAt);

/// <summary>How long to keep customers' details on orders.</summary>
public sealed record CustomerDetailsSettingsRequest
{
    /// <summary>How many days after an order was placed its customer's details are emptied, from 30 to 3650; null keeps them.</summary>
    public required int? KeepDays { get; init; }
}
