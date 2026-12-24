using System.Security.Cryptography;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Api.Endpoints;
using Demo.Api.Menus;
using Demo.Api.OpenApi;
using Demo.Data;
using Demo.Features.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Demo.Api.Storefront;

/// <summary>What anyone can see of a restaurant without signing in: its stores and what each sells (D9.3, D14.1).</summary>
internal static class StorefrontEndpoints
{
    private const string ETagDescription = "The version to send in If-None-Match when reading it again.";

    public static void Map(ApiRouteGroups groups)
    {
        groups.Restaurant.MapGroup("/stores").WithTags("Stores").MapGet("/", StoresAsync)
            .AllowAnonymousAccess()
            .WithSummary("The restaurant's stores")
            .WithDescription("The stores that take orders, by name. It has an ETag for If-None-Match.")
            .Produces<StorefrontStoresResponse>()
            .ReturnsETag(StatusCodes.Status200OK, ETagDescription)
            .Produces(StatusCodes.Status304NotModified);
        groups.Storefront.MapGroup("/menu").WithTags("Menu").MapGet("/", MenuAsync)
            .AllowAnonymousAccess()
            .WithSummary("What a store sells now")
            .WithDescription("Only what the store offers, at its own prices, with what is sold out marked. It has an ETag for If-None-Match.")
            .Produces<StorefrontMenuResponse>()
            .ReturnsETag(StatusCodes.Status200OK, ETagDescription)
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<FileContentHttpResult> StoresAsync(
        DemoDbContext db, ITenantContext tenant, TimeProvider time, IOptions<JsonOptions> json, HttpContext context, CancellationToken cancellationToken)
    {
        var name = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.Name).SingleAsync(cancellationToken);
        var stores = await db.SellingStores().OrderBy(store => store.Name).ThenBy(store => store.Slug).ToListAsync(cancellationToken);
        var hours = (await db.StoreOpeningPeriods.AsNoTracking().ToListAsync(cancellationToken)).ToLookup(period => period.StoreId);
        var now = time.GetUtcNow().UtcDateTime;

        return Cached(context, json, new StorefrontStoresResponse(name,
        [
            .. stores.Select(store => new StorefrontStoreResponse(
                store.Slug,
                store.Name,
                store.TimeZone,
                OpeningHours.IsOpenAt(hours[store.Id], store.TimeZone, now),
                OpeningHours.NextOpening([.. hours[store.Id]], store.TimeZone, now))),
        ]));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> MenuAsync(
        string storeSlug,
        DemoDbContext db,
        MenuResolver resolver,
        MediaUrls media,
        ITenantContext tenant,
        TimeProvider time,
        IOptions<JsonOptions> json,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        var now = time.GetUtcNow().UtcDateTime;
        var restaurant = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => new { row.Name, row.Currency }).SingleAsync(cancellationToken);
        var menu = await resolver.ResolveAsync(store, restaurant.Currency, MenuChannel.Web, now, cancellationToken);
        var ordering = await db.StoreOrderingSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken)
            ?? StoreOrderingSettings.Default(store.Id);
        var payments = await db.StorePaymentSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken);
        var surcharge = payments?.SurchargeOn(store.DateAt(now));
        return Cached(context, json, StorefrontMenuResponse.From(restaurant.Name, restaurant.Currency, store, ordering, surcharge, menu, media));
    }

    /// <summary>The same for everyone, so browsers and proxies may keep it, but ask each time whether it changed: a
    /// page that is told of a change reads it again at once (D11.1).</summary>
    private static FileContentHttpResult Cached<T>(HttpContext context, IOptions<JsonOptions> json, T response)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(response, json.Value.SerializerOptions);
        if (context.Response.Headers.SetCookie.Count == 0)
        {
            context.Response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue { Public = true, NoCache = true };
        }

        return TypedResults.Bytes(
            body, "application/json; charset=utf-8", entityTag: new EntityTagHeaderValue($"\"{Convert.ToBase64String(SHA256.HashData(body))}\""));
    }
}
