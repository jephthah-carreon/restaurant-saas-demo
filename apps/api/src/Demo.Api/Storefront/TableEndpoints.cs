using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Features.Storefront;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Storefront;

/// <summary>Where the QR code on a table leads (D10.3 (8)).</summary>
internal static class TableEndpoints
{
    public static void Map(RouteGroupBuilder restaurant) =>
        restaurant.MapGroup("/tables").WithTags("Tables").MapPost("/lookup", FindAsync)
            .AllowAnonymousAccess()
            .WithSummary("The table a QR code stands on")
            .WithDescription("Send the token from the code's link. It goes in the body, so it never stands in a log of addresses. "
                + "A changed or replaced code finds nothing.")
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>The table the token stands on now; <see langword="null"/> when the token is changed, or no longer good.</summary>
    public static async Task<StoreTable?> TableOfAsync(this DemoDbContext db, TableTokens tokens, string token, CancellationToken cancellationToken) =>
        TableTokens.TableIdOf(token) is { } id
        && await db.StoreTables.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) is { } table
        && tokens.IsFor(token, table)
            ? table
            : null;

    private static async Task<Results<Ok<FoundTableResponse>, ProblemHttpResult>> FindAsync(
        FindTableRequest request, DemoDbContext db, TableTokens tokens, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        return await db.TableOfAsync(tokens, request.Token ?? "", cancellationToken) is { } table
            && await db.SellingStores().Where(store => store.Id == table.StoreId).Select(store => store.Slug).SingleOrDefaultAsync(cancellationToken) is { } slug
            ? TypedResults.Ok(new FoundTableResponse(slug, table.Name))
            : ApiProblems.For(ErrorCatalogue.NotFound, "There's no table for this code.");
    }
}

/// <summary>Asks which table a code stands on.</summary>
public sealed record FindTableRequest
{
    /// <summary>The token from the code's link. A wrong or missing one is answered with 404.</summary>
    public string? Token { get; init; }
}

/// <summary>The table a code stands on.</summary>
/// <param name="StoreSlug">The address of its store on the storefront.</param>
/// <param name="Name">What the store calls it.</param>
public sealed record FoundTableResponse(string StoreSlug, string Name);
