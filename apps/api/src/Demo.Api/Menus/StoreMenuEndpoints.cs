using System.Linq.Expressions;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Data;
using Demo.Features.Menus;
using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>
/// What one store changes about the shared menu (D9.3): its own prices, what it hides and what is sold out. A member does
/// this in the stores they work in (D6.4), also in the demo's shared restaurants, since none of it is text (D21.1).
/// </summary>
internal static class StoreMenuEndpoints
{
    /// <summary>The version of a store's item or option nobody has saved.</summary>
    internal static readonly byte[] NeverSaved = new byte[8];

    private const string NoPermissionReason = "Your role can't change the menu.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var menu = backoffice.MapGroup("/stores/{storeId:guid}/menu")
            .WithTags("Store menu")
            .RequirePermission(Permissions.Menus.Read)
            .ProducesProblem(StatusCodes.Status404NotFound);
        menu.MapGet("/", GetAsync)
            .WithSummary("The menu at one store")
            .WithDescription("Every item and modifier option with its shared price, what the store changes about it, and whether it is sold out there.");

        menu.MapPut("/items/{menuItemId:guid}", SaveItemAsync)
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Set a store's price, hiding and place for an item")
            .WithDescription("Needs If-Match with the item's ETag from the store's menu; one nobody has saved has its own ETag there. An empty price or place goes back to the shared menu's.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        menu.MapPut("/options/{modifierOptionId:guid}", SaveOptionAsync)
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Set a store's price and hiding for a modifier option")
            .WithDescription("Needs If-Match with the option's ETag from the store's menu; one nobody has saved has its own ETag there. An empty price goes back to the shared menu's.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        menu.MapPut("/items/{menuItemId:guid}/sold-out", (
                Guid storeId, Guid menuItemId, SoldOutRequest request, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, TimeProvider time, CancellationToken cancellationToken) =>
                MarkAsync(storeId, SoldOutThing.Item(menuItemId), request, db, members, tenant, time, cancellationToken))
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Mark an item sold out at a store")
            .WithDescription("Until a time, or until someone marks it back in stock. Marking it again changes the time. It leaves the store's price for it alone.")
            .ProducesValidationProblem();
        menu.MapDelete("/items/{menuItemId:guid}/sold-out", (
                Guid storeId, Guid menuItemId, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken) =>
                ClearAsync(storeId, SoldOutThing.Item(menuItemId), db, members, tenant, cancellationToken))
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Mark an item back in stock at a store")
            .WithDescription("Does nothing when it is in stock already.");
        menu.MapPut("/options/{modifierOptionId:guid}/sold-out", (
                Guid storeId, Guid modifierOptionId, SoldOutRequest request, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, TimeProvider time, CancellationToken cancellationToken) =>
                MarkAsync(storeId, SoldOutThing.Option(modifierOptionId), request, db, members, tenant, time, cancellationToken))
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Mark a modifier option sold out at a store")
            .WithDescription("Until a time, or until someone marks it back in stock. Marking it again changes the time. It leaves the store's price for it alone.")
            .ProducesValidationProblem();
        menu.MapDelete("/options/{modifierOptionId:guid}/sold-out", (
                Guid storeId, Guid modifierOptionId, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken) =>
                ClearAsync(storeId, SoldOutThing.Option(modifierOptionId), db, members, tenant, cancellationToken))
            .RequirePermission(Permissions.Menus.Write)
            .WithSummary("Mark a modifier option back in stock at a store")
            .WithDescription("Does nothing when it is in stock already.");
    }

    private static async Task<Results<Ok<StoreMenuResponse>, ProblemHttpResult>> GetAsync(
        Guid storeId,
        DemoDbContext db,
        MenuResolver resolver,
        IMemberAccessProvider members,
        ITenantContext tenant,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is not { } storeName)
        {
            return MemberStores.NotFound();
        }

        var currency = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.Currency).SingleAsync(cancellationToken);
        var items = await db.MenuItems.AsNoTracking().OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync(cancellationToken);
        var options = await db.ModifierOptions.AsNoTracking()
            .Join(db.ModifierGroups, option => option.ModifierGroupId, group => group.Id, (option, group) => new { Option = option, GroupName = group.Name })
            .OrderBy(row => row.GroupName).ThenBy(row => row.Option.ModifierGroupId).ThenBy(row => row.Option.SortOrder).ThenBy(row => row.Option.Id)
            .ToListAsync(cancellationToken);
        var savedItems = await db.StoreMenuItems.AsNoTracking().Where(row => row.StoreId == storeId).ToDictionaryAsync(row => row.MenuItemId, cancellationToken);
        var savedOptions = await db.StoreModifierOptions.AsNoTracking().Where(row => row.StoreId == storeId).ToDictionaryAsync(row => row.ModifierOptionId, cancellationToken);

        var now = time.GetUtcNow().UtcDateTime;
        var soldOut = (await db.StoreSoldOuts.AsNoTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken)).FindAll(row => row.IsSoldOutAt(now));
        var setBy = await NamesAsync(db, soldOut, cancellationToken);
        var soldOutById = soldOut.ToDictionary(
            row => (row.MenuItemId ?? row.ModifierOptionId)!.Value,
            row => SoldOutResponse.From(row, row.SetByMembershipId is { } id ? setBy.GetValueOrDefault(id) : null));

        var store = await db.Stores.AsNoTracking().SingleAsync(row => row.Id == storeId, cancellationToken);
        var sold = await resolver.ResolveAsync(store, currency, MenuChannel.Web, now, cancellationToken);

        // A part can be in no category, so it is looked for in the combos too.
        var offered = sold.Categories.SelectMany(category => category.Items).ToList();
        var parts = offered.SelectMany(item => item.Groups).SelectMany(group => group.Options).Select(option => option.Part).OfType<ResolvedItem>();

        var readOnlyReason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Menus.Write) != true ? NoPermissionReason
            : null;
        return TypedResults.Ok(new StoreMenuResponse(
            storeId,
            storeName,
            currency,
            readOnlyReason is null,
            readOnlyReason,
            [.. items.Select(item => StoreMenuItemResponse.From(item, savedItems.GetValueOrDefault(item.Id), soldOutById.GetValueOrDefault(item.Id), currency))],
            [.. options.Select(row => StoreModifierOptionResponse.From(
                row.Option, row.GroupName, savedOptions.GetValueOrDefault(row.Option.Id), soldOutById.GetValueOrDefault(row.Option.Id), currency))],
            [
                .. offered.Concat(parts).DistinctBy(item => item.Item.Id).Where(item => item.Lacking.Count > 0)
                    .Select(item => new LackingItemResponse(item.Item.Id, [.. item.Lacking.Select(group => group.Name)])),
            ]));
    }

    private static async Task<Results<Ok<StoreMenuItemResponse>, ValidationProblem, ProblemHttpResult>> SaveItemAsync(
        Guid storeId,
        Guid menuItemId,
        StoreMenuItemRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await StoreNameAsync(db, await members.GetAsync(cancellationToken), storeId, cancellationToken) is null)
        {
            return MemberStores.NotFound();
        }

        if (await db.MenuItems.AsNoTracking().SingleOrDefaultAsync(item => item.Id == menuItemId, cancellationToken) is not { } item)
        {
            return MenuEdit.NotFound("item");
        }

        var saved = await db.StoreMenuItems.AsTracking().SingleOrDefaultAsync(row => row.StoreId == storeId && row.MenuItemId == menuItemId, cancellationToken);
        if (MenuEdit.VersionProblem(context, saved?.RowVersion ?? NeverSaved, "store's item") is { } version)
        {
            return version;
        }

        var errors = Problems(edit, nameof(request.Price), request.Price, request.IsHidden);
        if (request.SortOrder is < 0 or > StoreMenuItem.MaxSortOrder)
        {
            errors[nameof(request.SortOrder)] = [$"Enter a place from 0 to {StoreMenuItem.MaxSortOrder}, or leave it empty."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        if (saved is null)
        {
            saved = new StoreMenuItem { StoreId = storeId, MenuItemId = menuItemId };
            db.StoreMenuItems.Add(saved);
        }

        saved.Price = request.Price?.Amount;
        saved.IsHidden = request.IsHidden!.Value;
        saved.SortOrder = request.SortOrder;
        var soldOut = await SoldOutAsync(db, storeId, SoldOutThing.Item(menuItemId), time, cancellationToken);
        await edit.SaveAsync(cancellationToken);
        var response = StoreMenuItemResponse.From(item, saved, soldOut, edit.Currency);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<StoreModifierOptionResponse>, ValidationProblem, ProblemHttpResult>> SaveOptionAsync(
        Guid storeId,
        Guid modifierOptionId,
        StoreModifierOptionRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await StoreNameAsync(db, await members.GetAsync(cancellationToken), storeId, cancellationToken) is null)
        {
            return MemberStores.NotFound();
        }

        var found = await db.ModifierOptions.AsNoTracking()
            .Where(option => option.Id == modifierOptionId)
            .Join(db.ModifierGroups, option => option.ModifierGroupId, group => group.Id, (option, group) => new { Option = option, GroupName = group.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return MenuEdit.NotFound("modifier option");
        }

        var saved = await db.StoreModifierOptions.AsTracking()
            .SingleOrDefaultAsync(row => row.StoreId == storeId && row.ModifierOptionId == modifierOptionId, cancellationToken);
        if (MenuEdit.VersionProblem(context, saved?.RowVersion ?? NeverSaved, "store's option") is { } version)
        {
            return version;
        }

        if (Problems(edit, nameof(request.PriceDelta), request.PriceDelta, request.IsHidden) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (saved is null)
        {
            saved = new StoreModifierOption { StoreId = storeId, ModifierOptionId = modifierOptionId };
            db.StoreModifierOptions.Add(saved);
        }

        saved.PriceDelta = request.PriceDelta?.Amount;
        saved.IsHidden = request.IsHidden!.Value;
        var soldOut = await SoldOutAsync(db, storeId, SoldOutThing.Option(modifierOptionId), time, cancellationToken);
        await edit.SaveAsync(cancellationToken);
        var response = StoreModifierOptionResponse.From(found.Option, found.GroupName, saved, soldOut, edit.Currency);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<SoldOutResponse>, ValidationProblem, ProblemHttpResult>> MarkAsync(
        Guid storeId,
        SoldOutThing thing,
        SoldOutRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        var member = await members.GetAsync(cancellationToken);
        if (await NotFoundAsync(db, member, storeId, thing, cancellationToken) is { } notFound)
        {
            return notFound;
        }

        if (request.ForHours is < 1 or > SoldOutRequest.MaxHours)
        {
            return ApiProblems.Validation(new Dictionary<string, string[]> { [nameof(request.ForHours)] = [$"Choose 1 to {SoldOutRequest.MaxHours} hours, or leave it empty."] });
        }

        var row = await db.StoreSoldOuts.AsTracking().Where(row => row.StoreId == storeId).SingleOrDefaultAsync(thing.Matches, cancellationToken);
        if (row is null)
        {
            row = new StoreSoldOut { StoreId = storeId, MenuItemId = thing.MenuItemId, ModifierOptionId = thing.ModifierOptionId };
            db.StoreSoldOuts.Add(row);
        }

        row.UntilUtc = request.ForHours is { } hours ? time.GetUtcNow().UtcDateTime.AddHours(hours) : null;

        // Platform support has no membership.
        row.SetByMembershipId = member is { MembershipId: var id } && id != Guid.Empty ? id : null;
        await edit.SaveAsync(cancellationToken);
        return TypedResults.Ok(SoldOutResponse.From(row, row.SetByMembershipId is null ? null : member!.DisplayName));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ClearAsync(
        Guid storeId, SoldOutThing thing, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await NotFoundAsync(db, await members.GetAsync(cancellationToken), storeId, thing, cancellationToken) is { } notFound)
        {
            return notFound;
        }

        db.StoreSoldOuts.RemoveRange(await db.StoreSoldOuts.AsTracking().Where(row => row.StoreId == storeId).Where(thing.Matches).ToListAsync(cancellationToken));
        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<ProblemHttpResult?> NotFoundAsync(
        DemoDbContext db, MemberAccess? member, Guid storeId, SoldOutThing thing, CancellationToken cancellationToken) =>
        await StoreNameAsync(db, member, storeId, cancellationToken) is null ? MemberStores.NotFound()
        : thing.MenuItemId is { } menuItemId && !await db.MenuItems.AnyAsync(item => item.Id == menuItemId, cancellationToken) ? MenuEdit.NotFound("item")
        : thing.ModifierOptionId is { } optionId && !await db.ModifierOptions.AnyAsync(option => option.Id == optionId, cancellationToken) ? MenuEdit.NotFound("modifier option")
        : null;

    /// <summary>The store's name, or null when it isn't one the member works in.</summary>
    private static Task<string?> StoreNameAsync(DemoDbContext db, MemberAccess? member, Guid storeId, CancellationToken cancellationToken) =>
        db.StoresOf(member).Where(store => store.Id == storeId).Select(store => store.Name).SingleOrDefaultAsync(cancellationToken);

    private static Dictionary<string, string[]> Problems(MenuEdit edit, string priceField, Money? price, bool? isHidden)
    {
        var errors = new Dictionary<string, string[]>();
        if (price is not null && edit.PriceProblem(price) is { } problem)
        {
            errors[priceField] = [problem];
        }

        if (isHidden is null)
        {
            errors[nameof(StoreMenuItemRequest.IsHidden)] = ["Choose whether the store hides it."];
        }

        return errors;
    }

    private static async Task<SoldOutResponse?> SoldOutAsync(
        DemoDbContext db, Guid storeId, SoldOutThing thing, TimeProvider time, CancellationToken cancellationToken)
    {
        var row = await db.StoreSoldOuts.AsNoTracking().Where(row => row.StoreId == storeId).SingleOrDefaultAsync(thing.Matches, cancellationToken);
        return row is not null && row.IsSoldOutAt(time.GetUtcNow().UtcDateTime)
            ? SoldOutResponse.From(row, (await NamesAsync(db, [row], cancellationToken)).Values.SingleOrDefault())
            : null;
    }

    /// <summary>The names of the members who marked these sold out, archived members too.</summary>
    private static async Task<Dictionary<Guid, string>> NamesAsync(DemoDbContext db, List<StoreSoldOut> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.SetByMembershipId).OfType<Guid>().Distinct().ToList();
        return ids.Count == 0
            ? []
            : await db.Memberships.IncludeArchived()
                .Where(membership => ids.Contains(membership.Id))
                .ToDictionaryAsync(membership => membership.Id, membership => membership.DisplayName, cancellationToken);
    }

    /// <summary>An item or a modifier option, one of the two.</summary>
    private sealed record SoldOutThing(Guid? MenuItemId, Guid? ModifierOptionId)
    {
        public Expression<Func<StoreSoldOut, bool>> Matches => MenuItemId is { } menuItemId
            ? row => row.MenuItemId == menuItemId
            : row => row.ModifierOptionId == ModifierOptionId;

        public static SoldOutThing Item(Guid id) => new(id, null);

        public static SoldOutThing Option(Guid id) => new(null, id);
    }
}
