using System.Security.Cryptography;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Api.Endpoints;
using Demo.Api.Errors;
using Demo.Api.Menus;
using Demo.Api.OpenApi;
using Demo.Data;
using Demo.Features.Menus;
using Demo.Platform.Errors;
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
    private const int MaxAgeSeconds = 10;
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
        var stores = await SellingStores(db).OrderBy(store => store.Name).ThenBy(store => store.Slug).ToListAsync(cancellationToken);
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
        if (await SellingStores(db).SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "The restaurant has no store at this address.");
        }

        var restaurant = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => new { row.Name, row.Currency }).SingleAsync(cancellationToken);
        var menu = await resolver.ResolveAsync(store, restaurant.Currency, MenuChannel.Web, time.GetUtcNow().UtcDateTime, cancellationToken);
        return Cached(context, json, StorefrontMenuResponse.From(restaurant.Name, restaurant.Currency, store, menu, media));
    }

    private static IQueryable<Store> SellingStores(DemoDbContext db) => db.Stores.AsNoTracking().Where(store => store.Status == StoreStatus.Active);

    /// <summary>The same for everyone, so browsers and proxies keep it for a moment and then ask whether it changed.</summary>
    private static FileContentHttpResult Cached<T>(HttpContext context, IOptions<JsonOptions> json, T response)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(response, json.Value.SerializerOptions);
        if (context.Response.Headers.SetCookie.Count == 0)
        {
            context.Response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromSeconds(MaxAgeSeconds) };
        }

        return TypedResults.Bytes(
            body, "application/json; charset=utf-8", entityTag: new EntityTagHeaderValue($"\"{Convert.ToBase64String(SHA256.HashData(body))}\""));
    }
}
