using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>
/// The menu every store shares (D9.3), in the back office: <c>menus.read</c> reads it, and changing it takes
/// <c>menus.write</c> in every store (D6.4). The demo's shared restaurants keep their text (D21.1).
/// </summary>
internal static class MenuEndpoints
{
    private const string NoPermissionReason = "Your role can't change the menu.";
    private const string SomeStoresReason = "The menu covers every store, and you work in only some of them.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var menu = backoffice.MapGroup("/menu")
            .WithTags("Menu")
            .RequirePermission(Permissions.Menus.Read);

        menu.MapGet("/", GetAsync)
            .WithSummary("The restaurant's menu")
            .WithDescription("Every category, item and modifier group that isn't archived, each with the ETag to send when changing it, and what you can change.");

        MenuCategoryEndpoints.Map(menu);
        MenuItemEndpoints.Map(menu);
        ModifierGroupEndpoints.Map(menu);
        MenuImageEndpoints.Map(menu);
    }

    private static async Task<Ok<MenuResponse>> GetAsync(
        DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, MediaUrls media, HttpContext context, CancellationToken cancellationToken)
    {
        var restaurant = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Select(row => new { row.Currency, row.IsSeeded, IsVisitors = row.VisitorId != null })
            .SingleAsync(cancellationToken);
        var taxCategories = await db.TaxCategories.AsNoTracking().ToListAsync(cancellationToken);

        // Items come first: one whose links change during these reads then has its old ETag, so saving it answers 412
        // instead of undoing the change.
        var items = await db.MenuItems.AsNoTracking().OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync(cancellationToken);
        var imageIds = items.Select(item => item.ImageId).OfType<Guid>().Distinct().ToList();
        var images = await db.MenuImages.AsNoTracking().Where(image => imageIds.Contains(image.Id)).ToDictionaryAsync(image => image.Id, cancellationToken);
        var categories = await db.Categories.AsNoTracking()
            .OrderBy(category => category.SortOrder).ThenBy(category => category.Id)
            .ToListAsync(cancellationToken);
        var groups = await db.ModifierGroups.AsNoTracking().OrderBy(group => group.Name).ThenBy(group => group.Id).ToListAsync(cancellationToken);
        var options = (await db.ModifierOptions.AsNoTracking().ToListAsync(cancellationToken)).ToLookup(option => option.ModifierGroupId);

        // An item, category or group archived between these reads leaves links to nothing, so a link needs both its ends.
        var itemIds = items.Select(item => item.Id).ToHashSet();
        var categoryIds = categories.Select(category => category.Id).ToHashSet();
        var groupIds = groups.Select(group => group.Id).ToHashSet();
        var categoryLinks = (await db.CategoryItems.AsNoTracking().OrderBy(link => link.SortOrder).ThenBy(link => link.MenuItemId).ToListAsync(cancellationToken))
            .Where(link => itemIds.Contains(link.MenuItemId) && categoryIds.Contains(link.CategoryId))
            .ToList();
        var groupLinks = (await db.MenuItemModifierGroups.AsNoTracking().ToListAsync(cancellationToken))
            .Where(link => groupIds.Contains(link.ModifierGroupId))
            .ToLookup(link => link.MenuItemId);

        var itemsIn = categoryLinks.ToLookup(link => link.CategoryId, link => link.MenuItemId);
        var categoriesOf = categoryLinks.ToLookup(link => link.MenuItemId, link => link.CategoryId);
        var readOnlyReason = ReadOnlyReason(await members.GetAsync(cancellationToken), context);
        return TypedResults.Ok(new MenuResponse(
            restaurant.Currency,
            readOnlyReason is null,
            readOnlyReason,
            restaurant.IsSeeded,
            !restaurant.IsSeeded && !restaurant.IsVisitors,
            [.. taxCategories.OrderBy(category => category.Kind).Select(category => new TaxCategoryResponse(category.Id, category.Kind, category.Name))],
            [.. categories.Select(category => CategoryResponse.From(category, [.. itemsIn[category.Id]]))],
            ETags.For(ETags.VersionOf(categories.Select(category => category.Id))),
            [.. items.Select(item => MenuItemResponse.From(item, restaurant.Currency, categories.Select(category => category.Id).Where(categoriesOf[item.Id].Contains), groupLinks[item.Id], media.Of(item, images.GetValueOrDefault(item.ImageId ?? Guid.Empty))))],
            [.. groups.Select(group => ModifierGroupResponse.From(group, restaurant.Currency, options[group.Id]))],
            [.. PresetImages.All.Select(image => new PresetImageResponse(image.Key, image.Name, media.OfPreset(image.Key).Small.Url))],
            new MenuLimitsResponse(MenuLimits.Categories, MenuLimits.Items, MenuLimits.ModifierGroups, MenuLimits.OptionsPerGroup)));
    }

    private static string? ReadOnlyReason(MemberAccess? member, HttpContext context) =>
        SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
        : member?.Has(Permissions.Menus.Write) != true ? NoPermissionReason
        : !member.Stores.AllStores ? SomeStoresReason
        : null;
}
