using System.Globalization;
using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Api.Text;
using Demo.Data;
using Demo.Features.Storefront;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Stores;

/// <summary>
/// The tables of a store and the signed links on their QR codes (D10.3 (8)). The demo's shared restaurants are read-only:
/// every visitor sees a table's name, and the tour scans their codes.
/// </summary>
internal static partial class StoreTableEndpoints
{
    private const string SharedReason = "This is a shared demo restaurant, so its tables can't be changed.";
    private const string NoPermissionReason = "Your role can't change tables.";
    private const string SupportReason = "This support session can only look.";

    /// <summary>As people count: 2 before 10.</summary>
    private static readonly StringComparer _byName = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    public static void Map(RouteGroupBuilder backoffice)
    {
        var tables = backoffice.MapGroup("/stores/{storeId:guid}/tables")
            .WithTags("Store tables")
            .RequirePermission(Permissions.Stores.Read)
            .ProducesProblem(StatusCodes.Status404NotFound);
        tables.MapGet("/", ListAsync)
            .WithSummary("A store's tables and their links")
            .WithDescription("Each table with the link for its QR code, which opens the store's menu for an order at that table.");
        tables.MapPost("/", AddAsync)
            .RequirePermission(Permissions.Stores.TablesWrite)
            .WithSummary("Add a table")
            .WithDescription("Needs stores.tables.write. Read-only in a shared demo restaurant, like every change here.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        Change(tables.MapPut("/{tableId:guid}", RenameAsync))
            .WithSummary("Rename a table")
            .WithDescription("Needs stores.tables.write and If-Match with the table's ETag. Its link stays the same.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem();
        Change(tables.MapPost("/{tableId:guid}/replace-code", ReplaceCodeAsync))
            .WithSummary("Replace a table's code")
            .WithDescription("Needs stores.tables.write and If-Match with the table's ETag. Gives the table a new link; the earlier ones stop working at once.")
            .ReturnsETag(StatusCodes.Status200OK);
        Change(tables.MapDelete("/{tableId:guid}", ArchiveAsync))
            .WithSummary("Archive a table")
            .WithDescription("Needs stores.tables.write and If-Match with the table's ETag. Its link stops working at once and its name is free again. Past orders keep the name.");
    }

    private static RouteHandlerBuilder Change(RouteHandlerBuilder endpoint) => endpoint
        .RequirePermission(Permissions.Stores.TablesWrite)
        .RequiresIfMatch()
        .ProducesProblem(StatusCodes.Status412PreconditionFailed)
        .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Results<Ok<StoreTablesResponse>, ProblemHttpResult>> ListAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, TableTokens tokens, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        var store = await db.StoresOf(member).Where(row => row.Id == storeId).Select(row => new { row.Name, row.TenantId }).SingleOrDefaultAsync(cancellationToken);
        if (store is null)
        {
            return MemberStores.NotFound();
        }

        var tables = await db.StoreTables.Where(table => table.StoreId == storeId).ToListAsync(cancellationToken);
        var host = await HostAsync(db, store.TenantId, cancellationToken);
        var readOnlyReason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Stores.TablesWrite) != true ? NoPermissionReason
            : await IsSharedAsync(db, store.TenantId, cancellationToken) ? SharedReason
            : null;
        return TypedResults.Ok(new StoreTablesResponse(
            storeId,
            store.Name,
            [.. tables.OrderBy(table => table.Name, _byName).Select(table => StoreTableResponse.From(table, host, tokens))],
            readOnlyReason is null,
            readOnlyReason));
    }

    private static async Task<Results<Created<StoreTableResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        Guid storeId,
        StoreTableRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        TableTokens tokens,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await RefusedAsync(db, members, storeId, cancellationToken) is { } refused)
        {
            return refused;
        }

        var name = request.Name?.Trim() ?? "";
        if (await NameProblemAsync(db, storeId, null, name, cancellationToken) is { } problem)
        {
            return ApiProblems.Validation(nameof(request.Name), [problem]);
        }

        if (await db.StoreTables.CountAsync(row => row.StoreId == storeId, cancellationToken) >= StoreTable.MaxPerStore)
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, $"A store has room for {StoreTable.MaxPerStore} tables. Archive one to add another.");
        }

        var table = db.StoreTables.Add(new StoreTable { StoreId = storeId, Name = name }).Entity;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var response = await RespondAsync(db, table, tokens, context, cancellationToken);
        return TypedResults.Created($"/api/backoffice/stores/{storeId}/tables/{table.Id}", response);
    }

    private static async Task<Results<Ok<StoreTableResponse>, ValidationProblem, ProblemHttpResult>> RenameAsync(
        Guid storeId,
        Guid tableId,
        StoreTableRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        TableTokens tokens,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var (table, refused) = await FindAsync(db, members, storeId, tableId, context, cancellationToken);
        if (table is null)
        {
            return refused!;
        }

        var name = request.Name?.Trim() ?? "";
        if (await NameProblemAsync(db, storeId, tableId, name, cancellationToken) is { } problem)
        {
            return ApiProblems.Validation(nameof(request.Name), [problem]);
        }

        table.Name = name;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(await RespondAsync(db, table, tokens, context, cancellationToken));
    }

    private static async Task<Results<Ok<StoreTableResponse>, ProblemHttpResult>> ReplaceCodeAsync(
        Guid storeId,
        Guid tableId,
        DemoDbContext db,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TableTokens tokens,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var (table, refused) = await FindAsync(db, members, storeId, tableId, context, cancellationToken);
        if (table is null)
        {
            return refused!;
        }

        table.ReplaceCode();
        audit.Record(new AuditIntent("table.code_replaced", nameof(StoreTable), table.Id.ToString("D")));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(await RespondAsync(db, table, tokens, context, cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ArchiveAsync(
        Guid storeId,
        Guid tableId,
        DemoDbContext db,
        IMemberAccessProvider members,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var (table, refused) = await FindAsync(db, members, storeId, tableId, context, cancellationToken);
        if (table is null)
        {
            return refused!;
        }

        table.ArchivedAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>The table to change, tracked, once the change is allowed and made to the version there now.</summary>
    private static async Task<(StoreTable? Table, ProblemHttpResult? Refused)> FindAsync(
        DemoDbContext db, IMemberAccessProvider members, Guid storeId, Guid tableId, HttpContext context, CancellationToken cancellationToken)
    {
        if (await RefusedAsync(db, members, storeId, cancellationToken) is { } refused)
        {
            return (null, refused);
        }

        if (await db.StoreTables.AsTracking().SingleOrDefaultAsync(row => row.StoreId == storeId && row.Id == tableId, cancellationToken) is not { } table)
        {
            return (null, ApiProblems.For(ErrorCatalogue.NotFound, "The store has no table with this id."));
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        return kind == IfMatchKind.Missing ? (null, ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the table's ETag in If-Match."))
            : kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(table.RowVersion)
                ? (null, ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The table changed since you opened it. Reload the tables and try again."))
            : (table, null);
    }

    /// <summary>Why the store's tables can't change; null when they can, with every other change to them held off until the transaction ends.</summary>
    private static async Task<ProblemHttpResult?> RefusedAsync(
        DemoDbContext db, IMemberAccessProvider members, Guid storeId, CancellationToken cancellationToken)
    {
        await db.LockUntilCommitAsync($"store-tables:{storeId}", cancellationToken);
        var tenantId = await db.StoresOf(await members.GetAsync(cancellationToken))
            .Where(store => store.Id == storeId)
            .Select(store => (Guid?)store.TenantId)
            .SingleOrDefaultAsync(cancellationToken);
        return tenantId is not { } id ? MemberStores.NotFound()
            : await IsSharedAsync(db, id, cancellationToken) ? ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedReason)
            : null;
    }

    private static Task<bool> IsSharedAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.Where(row => row.Id == tenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken);

    private static Task<string> HostAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.TenantHosts.Where(row => row.TenantId == tenantId)
            .OrderByDescending(row => row.IsPrimary).ThenBy(row => row.CreatedAtUtc)
            .Select(row => row.Host)
            .FirstAsync(cancellationToken);

    private static async Task<StoreTableResponse> RespondAsync(
        DemoDbContext db, StoreTable table, TableTokens tokens, HttpContext context, CancellationToken cancellationToken)
    {
        var response = StoreTableResponse.From(table, await HostAsync(db, table.TenantId, cancellationToken), tokens);
        context.Response.Headers.ETag = response.Etag;
        return response;
    }

    /// <summary>What is wrong with the name for this table, or null. The database compares names, as its unique index does.</summary>
    private static async Task<string?> NameProblemAsync(
        DemoDbContext db, Guid storeId, Guid? tableId, string name, CancellationToken cancellationToken) =>
        name.Length is 0 or > StoreTable.MaxNameLength ? $"Enter a name of up to {StoreTable.MaxNameLength} characters."
        : !OneLine().IsMatch(name) ? TextRules.OneLineError
        : await db.StoreTables.AnyAsync(row => row.StoreId == storeId && row.Id != tableId && row.Name == name, cancellationToken) ? "This store already has a table with this name."
        : null;

    [GeneratedRegex($"^{TextRules.OneLine}$")]
    private static partial Regex OneLine();
}

/// <summary>A store's tables.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="Tables">Its tables by name, with 2 before 10.</param>
/// <param name="CanChange">Whether you can change them.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside them; null when you can.</param>
public sealed record StoreTablesResponse(
    Guid StoreId, string StoreName, IReadOnlyList<StoreTableResponse> Tables, bool CanChange, string? ReadOnlyReason);

/// <summary>A table and the link on its QR code.</summary>
/// <param name="Id">The table.</param>
/// <param name="Name">What the table says, such as 12 or Patio 3.</param>
/// <param name="Link">The address its QR code holds. Its token stands after the #, so it never reaches a server's log.</param>
/// <param name="Etag">The version to send in If-Match when changing it.</param>
public sealed record StoreTableResponse(Guid Id, string Name, string Link, string Etag)
{
    internal static StoreTableResponse From(StoreTable table, string host, TableTokens tokens)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(tokens);
        return new(table.Id, table.Name, $"https://{host}/table#t={tokens.For(table)}", ETags.For(table.RowVersion));
    }
}

/// <summary>A table's name.</summary>
public sealed record StoreTableRequest
{
    /// <summary>What the table says; up to 20 characters, and no other table of the store has it. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }
}
