using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Text;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>What the restaurant sells. An item is saved with the categories it is in and the modifier groups it offers.</summary>
internal static class MenuItemEndpoints
{
    private const string Thing = "item";

    public static void Map(RouteGroupBuilder menu)
    {
        var items = menu.MapGroup("/items").RequirePermission(Permissions.Menus.Write).RequireAllStores();
        items.MapPost("/", AddAsync)
            .WithSummary("Add an item")
            .WithDescription("Adds an item or a combo at the end of each category you name. A combo's groups can have options that stand for items. Refused in a shared demo restaurant, and when the menu has 50 items.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        items.MapPost("/from-preset", AddPresetAsync)
            .WithSummary("Add a preset dish")
            .WithDescription("Adds one of the preset dishes as it is, at the end of each category you name; the only way to add an item in a shared demo restaurant. "
                + "Answers 409 when the menu already has the dish, or has 50 items.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        menu.MapGet("/preset-dishes", ListPresetsAsync)
            .WithSummary("Dishes to add to the menu")
            .WithDescription("About 40 ready-made dishes with a suggested price, and whether each is on the menu.");
        items.MapPut("/{menuItemId:guid}", UpdateAsync)
            .WithSummary("Change an item")
            .WithDescription("Replaces the item, its categories and its modifier groups. It keeps its place in the categories it stays in. Needs If-Match with the item's ETag. "
                + "A shared demo restaurant's items keep their name and description.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        items.MapDelete("/{menuItemId:guid}", ArchiveAsync)
            .WithSummary("Archive an item")
            .WithDescription("Takes the item off the menu at every store. Needs If-Match with the item's ETag.")
            .RequiresIfMatch()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Created<MenuItemResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        MenuItemRequest request, DemoDbContext db, ITenantContext tenant, MediaUrls media, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (edit.TextLocked)
        {
            return MenuEdit.PresetsOnly();
        }

        return await CreateAsync(request, db, edit, media, time, context, cancellationToken);
    }

    private static async Task<Ok<List<PresetDishResponse>>> ListPresetsAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var currency = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.Currency).SingleAsync(cancellationToken);
        var taxCategories = await db.TaxCategories.ToDictionaryAsync(category => category.Kind, category => category.Id, cancellationToken);
        var names = (await db.MenuItems.Select(item => item.Name).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return TypedResults.Ok(PresetDishes.All
            .Select(dish => new PresetDishResponse(
                dish.Key,
                dish.Name,
                dish.Description,
                new Money(dish.SuggestedPrice, currency),
                taxCategories[dish.TaxCategory],
                dish.DietaryTags,
                dish.ImageKey,
                names.Contains(dish.Name)))
            .ToList());
    }

    private static async Task<Results<Created<MenuItemResponse>, ValidationProblem, ProblemHttpResult>> AddPresetAsync(
        PresetItemRequest request, DemoDbContext db, ITenantContext tenant, MediaUrls media, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        if (PresetDishes.All.SingleOrDefault(dish => dish.Key == request.PresetKey) is not { } dish)
        {
            return ApiProblems.Validation(nameof(PresetItemRequest.PresetKey), ["Choose one of the preset dishes."]);
        }

        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await db.MenuItems.AnyAsync(item => item.Name == dish.Name, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, $"{dish.Name} is already on the menu.");
        }

        var item = new MenuItemRequest
        {
            Name = dish.Name,
            Description = dish.Description,
            BasePrice = request.BasePrice,
            TaxCategoryId = await db.TaxCategories.Where(category => category.Kind == dish.TaxCategory).Select(category => category.Id).SingleAsync(cancellationToken),
            DietaryTags = dish.DietaryTags,
            CategoryIds = request.CategoryIds,
            ModifierGroups = [],
            PresetImageKey = dish.ImageKey,
        };
        return await CreateAsync(item, db, edit, media, time, context, cancellationToken);
    }

    private static async Task<Results<Created<MenuItemResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        MenuItemRequest request, DemoDbContext db, MenuEdit edit, MediaUrls media, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var kind = request.Kind ?? MenuItemKind.Standard;
        if (await ProblemsAsync(db, edit, request, null, kind, cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (await db.MenuItems.CountAsync(cancellationToken) >= MenuLimits.Items)
        {
            return MenuEdit.Full(MenuLimits.Items, "items");
        }

        var item = new MenuItem
        {
            Kind = kind,
            Name = MenuText.Clean(request.Name)!,
            BasePrice = request.BasePrice!.Amount,
            TaxCategoryId = request.TaxCategoryId!.Value,
        };
        db.MenuItems.Add(item);
        Apply(item, request);
        await LinkAsync(db, item.Id, request, cancellationToken);
        await ShowImageAsync(db, item, request.ImageId, time, cancellationToken);
        await edit.SaveAsync(cancellationToken);
        var response = await ReadAsync(db, item, edit.Currency, media, cancellationToken);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/backoffice/menu/items/{item.Id}", response);
    }

    private static async Task<Results<Ok<MenuItemResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid menuItemId,
        MenuItemRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        MediaUrls media,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, menuItemId, cancellationToken) is not { } item)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, item.RowVersion, Thing) is { } version)
        {
            return version;
        }

        if (await ProblemsAsync(db, edit, request, item.Id, item.Kind, cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (edit.TextLocked && (MenuText.Clean(request.Name) != item.Name || MenuText.Clean(request.Description) != item.Description))
        {
            return MenuEdit.TextRefused();
        }

        if (edit.TextLocked && item.Kind == MenuItemKind.Combo
            && !(await db.MenuItemModifierGroups.Where(link => link.MenuItemId == item.Id).Select(link => link.ModifierGroupId).ToListAsync(cancellationToken))
                .ToHashSet().SetEquals(request.ModifierGroups!.Select(link => link.ModifierGroupId)))
        {
            return MenuEdit.PartsRefused();
        }

        Apply(item, request);
        await LinkAsync(db, item.Id, request, cancellationToken);
        await ShowImageAsync(db, item, request.ImageId, time, cancellationToken);
        if (db.ChangeTracker.HasChanges())
        {
            // The item's ETag covers its links, which have no version of their own.
            db.Entry(item).Property(row => row.UpdatedAtUtc).IsModified = true;
        }

        await edit.SaveAsync(cancellationToken);
        var response = await ReadAsync(db, item, edit.Currency, media, cancellationToken);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ArchiveAsync(
        Guid menuItemId, DemoDbContext db, ITenantContext tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, menuItemId, cancellationToken) is not { } item)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, item.RowVersion, Thing) is { } version)
        {
            return version;
        }

        // Nobody could put a combo together again in a shared demo restaurant.
        if (edit.TextLocked && (item.Kind == MenuItemKind.Combo || await db.ModifierOptions.AnyAsync(option => option.LinkedMenuItemId == item.Id, cancellationToken)))
        {
            return MenuEdit.PartsRefused();
        }

        item.ArchivedAtUtc = time.GetUtcNow().UtcDateTime;
        (await db.MenuItems.AsTracking().Where(other => other.MealUpgradeComboId == menuItemId).ToListAsync(cancellationToken)).ForEach(other => other.MealUpgradeComboId = null);
        db.CategoryItems.RemoveRange(await db.CategoryItems.AsTracking().Where(link => link.MenuItemId == menuItemId).ToListAsync(cancellationToken));
        db.MenuItemModifierGroups.RemoveRange(await db.MenuItemModifierGroups.AsTracking().Where(link => link.MenuItemId == menuItemId).ToListAsync(cancellationToken));
        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static Task<MenuItem?> FindAsync(DemoDbContext db, Guid menuItemId, CancellationToken cancellationToken) =>
        db.MenuItems.AsTracking().SingleOrDefaultAsync(item => item.Id == menuItemId, cancellationToken);

    private static void Apply(MenuItem item, MenuItemRequest request)
    {
        item.Name = MenuText.Clean(request.Name)!;
        item.Description = MenuText.Clean(request.Description);
        item.BasePrice = request.BasePrice!.Amount;
        item.TaxCategoryId = request.TaxCategoryId!.Value;
        item.DietaryTags = [.. request.DietaryTags!.Distinct().Order()];
        item.PresetImageKey = request.PresetImageKey;
        item.MealUpgradeComboId = request.MealUpgradeComboId;
    }

    /// <summary>Makes the item's links match the request; it goes last in each category it joins.</summary>
    private static async Task LinkAsync(DemoDbContext db, Guid itemId, MenuItemRequest request, CancellationToken cancellationToken)
    {
        var categoryLinks = await db.CategoryItems.AsTracking().Where(link => link.MenuItemId == itemId).ToListAsync(cancellationToken);
        db.CategoryItems.RemoveRange(categoryLinks.Where(link => !request.CategoryIds!.Contains(link.CategoryId)));
        var joined = request.CategoryIds!.Distinct().Except(categoryLinks.Select(link => link.CategoryId)).ToList();
        var lastPlaces = await db.CategoryItems
            .Where(link => joined.Contains(link.CategoryId))
            .GroupBy(link => link.CategoryId)
            .Select(links => new { links.Key, Last = links.Max(link => link.SortOrder) })
            .ToDictionaryAsync(links => links.Key, links => links.Last, cancellationToken);
        db.CategoryItems.AddRange(joined.Select(categoryId =>
            new CategoryItem { CategoryId = categoryId, MenuItemId = itemId, SortOrder = lastPlaces.TryGetValue(categoryId, out var last) ? last + 1 : 0 }));

        var groupLinks = await db.MenuItemModifierGroups.AsTracking().Where(link => link.MenuItemId == itemId).ToDictionaryAsync(link => link.ModifierGroupId, cancellationToken);
        foreach (var (index, wanted) in request.ModifierGroups!.Index())
        {
            if (!groupLinks.Remove(wanted.ModifierGroupId, out var link))
            {
                link = new MenuItemModifierGroup { MenuItemId = itemId, ModifierGroupId = wanted.ModifierGroupId };
                db.MenuItemModifierGroups.Add(link);
            }

            link.SortOrder = index;
            link.MinSelections = wanted.MinSelections;
            link.MaxSelections = wanted.MaxSelections;
        }

        db.MenuItemModifierGroups.RemoveRange(groupLinks.Values);
    }

    /// <summary>Gives the item its photo, and keeps track of which photos no item shows any more.</summary>
    private static async Task ShowImageAsync(DemoDbContext db, MenuItem item, Guid? imageId, TimeProvider time, CancellationToken cancellationToken)
    {
        var before = item.ImageId;
        if (before == imageId)
        {
            return;
        }

        item.ImageId = imageId;
        if (imageId is not null)
        {
            (await db.MenuImages.AsTracking().SingleAsync(image => image.Id == imageId, cancellationToken)).UnusedSinceUtc = null;
        }

        if (before is not null && !await db.MenuItems.IncludeArchived().AnyAsync(other => other.ImageId == before && other.Id != item.Id, cancellationToken))
        {
            (await db.MenuImages.AsTracking().SingleAsync(image => image.Id == before, cancellationToken)).UnusedSinceUtc = time.GetUtcNow().UtcDateTime;
        }
    }

    private static async Task<Dictionary<string, string[]>> ProblemsAsync(
        DemoDbContext db, MenuEdit edit, MenuItemRequest request, Guid? itemId, MenuItemKind kind, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        void Refuse(string field, string? problem)
        {
            if (problem is not null)
            {
                errors.TryAdd(field, [problem]);
            }
        }

        Refuse(nameof(request.Kind), !Enum.IsDefined(kind) ? "Choose standard or combo."
            : request.Kind is { } wantedKind && wantedKind != kind ? "What an item is can't be changed. Archive it and add another."
            : null);
        Refuse(nameof(request.Name), MenuText.NameProblem(request.Name, MenuItem.MaxNameLength));
        Refuse(nameof(request.Description), MenuText.Clean(request.Description)?.Length > MenuItem.MaxDescriptionLength
            ? $"Enter a description of up to {MenuItem.MaxDescriptionLength} characters."
            : null);
        Refuse(nameof(request.BasePrice), edit.PriceProblem(request.BasePrice));
        Refuse(nameof(request.TaxCategoryId), await db.TaxCategories.AnyAsync(category => category.Id == request.TaxCategoryId, cancellationToken)
            ? null
            : "Choose one of the restaurant's tax categories.");
        Refuse(nameof(request.DietaryTags), request.DietaryTags?.All(Enum.IsDefined) == true ? null : "List its dietary tags, or none.");

        Refuse(nameof(request.ImageId), request.ImageId is null || await db.MenuImages.AnyAsync(image => image.Id == request.ImageId, cancellationToken)
            ? null
            : "This photo is gone. Upload it again.");
        Refuse(nameof(request.PresetImageKey), request.PresetImageKey is null ? null
            : !PresetImages.Has(request.PresetImageKey) ? "Choose one of the preset images."
            : request.ImageId is not null ? "Choose a preset image or an uploaded photo, not both."
            : null);

        Refuse(nameof(request.MealUpgradeComboId), request.MealUpgradeComboId is not { } mealId ? null
            : kind == MenuItemKind.Combo ? "A combo is a meal already."
            : itemId is { } id && await HasPartAsync(db, mealId, id, cancellationToken) ? null
            : "Choose a combo that has this item as one of its options.");

        var categoryIds = request.CategoryIds?.Distinct().ToList();
        Refuse(nameof(request.CategoryIds), categoryIds is not null
            && await db.Categories.CountAsync(category => categoryIds.Contains(category.Id), cancellationToken) == categoryIds.Count
            ? null
            : "List the categories it is in, or none. Reload the menu if one is gone.");

        if (request.ModifierGroups is not { } wanted || wanted.Any(link => link is null))
        {
            Refuse(nameof(request.ModifierGroups), "List the modifier groups it offers, or none.");
            return errors;
        }

        var ids = wanted.Select(link => link.ModifierGroupId).ToList();
        var groups = await db.ModifierGroups
            .Where(group => ids.Contains(group.Id))
            .Select(group => new
            {
                group.Id,
                group.MinSelections,
                group.MaxSelections,
                Options = db.ModifierOptions.Count(option => option.ModifierGroupId == group.Id),
                Defaults = db.ModifierOptions.Count(option => option.ModifierGroupId == group.Id && option.IsDefault),
                HasParts = db.ModifierOptions.Any(option => option.ModifierGroupId == group.Id && option.LinkedMenuItemId != null),
            })
            .ToDictionaryAsync(group => group.Id, cancellationToken);
        foreach (var (index, link) in wanted.Index())
        {
            var field = $"{nameof(request.ModifierGroups)}[{index}]";
            if (!groups.Remove(link.ModifierGroupId, out var group))
            {
                Refuse($"{field}.{nameof(link.ModifierGroupId)}", "Choose each of the menu's modifier groups at most once.");
            }
            else if (group.HasParts && kind != MenuItemKind.Combo)
            {
                Refuse(field, "This group is made of menu items, so only a combo can offer it.");
            }
            else if (SelectionLimits.Problem(link.MinSelections ?? group.MinSelections, link.MaxSelections ?? group.MaxSelections, group.Options, group.Defaults) is { } problem)
            {
                // Name the limit the item sets itself: the group's own is changed on the group.
                var own = problem.Field == nameof(link.MinSelections) || link.MaxSelections is null ? nameof(link.MinSelections) : nameof(link.MaxSelections);
                Refuse($"{field}.{own}", problem.Message);
            }
        }

        return errors;
    }

    private static Task<bool> HasPartAsync(DemoDbContext db, Guid comboId, Guid itemId, CancellationToken cancellationToken) =>
        db.MenuItems.AnyAsync(
            combo => combo.Id == comboId && combo.Kind == MenuItemKind.Combo
                && db.MenuItemModifierGroups.Any(link => link.MenuItemId == comboId
                    && db.ModifierOptions.Any(option => option.ModifierGroupId == link.ModifierGroupId && option.LinkedMenuItemId == itemId)),
            cancellationToken);

    private static async Task<MenuItemResponse> ReadAsync(DemoDbContext db, MenuItem item, string currency, MediaUrls media, CancellationToken cancellationToken)
    {
        var categoryIds = await db.CategoryItems
            .Where(link => link.MenuItemId == item.Id)
            .Join(db.Categories, link => link.CategoryId, category => category.Id, (_, category) => category)
            .OrderBy(category => category.SortOrder).ThenBy(category => category.Id)
            .Select(category => category.Id)
            .ToListAsync(cancellationToken);
        var groups = await db.MenuItemModifierGroups.AsNoTracking().Where(link => link.MenuItemId == item.Id).ToListAsync(cancellationToken);
        var image = await db.MenuImages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == item.ImageId, cancellationToken);
        return MenuItemResponse.From(item, currency, categoryIds, groups, media.Of(item, image));
    }
}

/// <summary>An item as it should be. Fields are nullable so an unknown item answers 404 first.</summary>
public sealed record MenuItemRequest
{
    /// <summary>Whether it is a combo. It can't change afterwards. Leave it out for a standard item, or when changing one.</summary>
    public MenuItemKind? Kind { get; init; }

    /// <summary>What customers see; up to 100 characters. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }

    /// <summary>What it is; up to 500 characters, or empty for none.</summary>
    [VisitorText("a description", 160)]
    public string? Description { get; init; }

    /// <summary>The price before modifiers, in the restaurant's currency, from 0 to 10,000. Required.</summary>
    public Money? BasePrice { get; init; }

    /// <summary>One of the restaurant's tax categories. Required.</summary>
    public Guid? TaxCategoryId { get; init; }

    /// <summary>What it suits or warns about; empty for nothing. Required.</summary>
    public IReadOnlyList<DietaryTag>? DietaryTags { get; init; }

    /// <summary>The categories it is in; empty for none. Required.</summary>
    public IReadOnlyList<Guid>? CategoryIds { get; init; }

    /// <summary>The modifier groups it offers, in order; empty for none. Required.</summary>
    public IReadOnlyList<ItemModifierGroupRequest>? ModifierGroups { get; init; }

    /// <summary>The uploaded photo it shows; null for none.</summary>
    public Guid? ImageId { get; init; }

    /// <summary>The preset image it shows instead of an uploaded photo; null for none.</summary>
    public string? PresetImageKey { get; init; }

    /// <summary>The combo offered to who buys this item alone; null for none. One of its groups needs an option that stands for the item.</summary>
    public Guid? MealUpgradeComboId { get; init; }
}

/// <summary>A preset dish to add. It brings its own name, description, tax category and dietary tags.</summary>
public sealed record PresetItemRequest
{
    /// <summary>The dish's key. Required.</summary>
    public string? PresetKey { get; init; }

    /// <summary>The price, in the restaurant's currency, from 0 to 10,000. Required.</summary>
    public Money? BasePrice { get; init; }

    /// <summary>The categories it goes in; empty for none. Required.</summary>
    public IReadOnlyList<Guid>? CategoryIds { get; init; }
}

/// <summary>A modifier group on an item.</summary>
public sealed record ItemModifierGroupRequest
{
    /// <summary>One of the menu's modifier groups.</summary>
    public Guid ModifierGroupId { get; init; }

    /// <summary>The fewest options to choose on this item; null uses the group's.</summary>
    public int? MinSelections { get; init; }

    /// <summary>The most options to choose on this item; null uses the group's.</summary>
    public int? MaxSelections { get; init; }
}
