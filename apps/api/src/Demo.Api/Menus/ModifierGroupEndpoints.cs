using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Text;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>The choices customers make on items. A group is saved with all its options.</summary>
internal static class ModifierGroupEndpoints
{
    private const string Thing = "modifier group";

    public static void Map(RouteGroupBuilder menu)
    {
        var groups = menu.MapGroup("/modifier-groups").RequirePermission(Permissions.Menus.Write).RequireAllStores();
        groups.MapPost("/", AddAsync)
            .WithSummary("Add a modifier group")
            .WithDescription("Adds a group with its options, to offer on items. Refused in a shared demo restaurant, and when the menu has 30 groups.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        groups.MapPut("/{modifierGroupId:guid}", UpdateAsync)
            .WithSummary("Change a modifier group and its options")
            .WithDescription("Send every option in order: one with an id is changed, one without is added, and one left out is archived. Needs If-Match with the group's ETag. "
                + "A shared demo restaurant's groups keep their names and options; prices, order and limits can change.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        groups.MapDelete("/{modifierGroupId:guid}", ArchiveAsync)
            .WithSummary("Archive a modifier group")
            .WithDescription("Takes the group and its options off every item. Needs If-Match with the group's ETag. Refused in a shared demo restaurant.")
            .RequiresIfMatch()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Created<ModifierGroupResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        ModifierGroupRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (edit.TextLocked)
        {
            return MenuEdit.RowsRefused();
        }

        if (await ProblemsAsync(db, edit, request, [], [], cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (await db.ModifierGroups.CountAsync(cancellationToken) >= MenuLimits.ModifierGroups)
        {
            return MenuEdit.Full(MenuLimits.ModifierGroups, "modifier groups");
        }

        var group = new ModifierGroup { Name = MenuText.Clean(request.Name)! };
        db.ModifierGroups.Add(group);
        var options = Apply(db, group, [], request);
        await edit.SaveAsync(cancellationToken);
        var response = ModifierGroupResponse.From(group, edit.Currency, options);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/backoffice/menu/modifier-groups/{group.Id}", response);
    }

    private static async Task<Results<Ok<ModifierGroupResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid modifierGroupId,
        ModifierGroupRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, modifierGroupId, cancellationToken) is not { } group)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, group.RowVersion, Thing) is { } version)
        {
            return version;
        }

        var options = await OptionsAsync(db, modifierGroupId, cancellationToken);
        var uses = await db.MenuItemModifierGroups
            .Where(link => link.ModifierGroupId == modifierGroupId)
            .Join(db.MenuItems, link => link.MenuItemId, item => item.Id, (link, item) => new ItemLimits(item.Name, item.Kind, link.MinSelections, link.MaxSelections))
            .ToListAsync(cancellationToken);
        if (await ProblemsAsync(db, edit, request, options, uses, cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (edit.TextLocked)
        {
            if (request.Options!.Count != options.Count || request.Options.Any(option => option.Id is null))
            {
                return MenuEdit.RowsRefused();
            }

            if (MenuText.Clean(request.Name) != group.Name
                || MenuText.Clean(request.KitchenName) != group.KitchenName
                || request.Options.Any(option => MenuText.Clean(option.Name) != options.Single(row => row.Id == option.Id).Name))
            {
                return MenuEdit.TextRefused();
            }

            if (request.Options.Any(option => option.LinkedMenuItemId != options.Single(row => row.Id == option.Id).LinkedMenuItemId))
            {
                return MenuEdit.PartsRefused();
            }
        }

        var kept = Apply(db, group, options, request);
        foreach (var dropped in options.Except(kept))
        {
            dropped.ArchivedAtUtc = time.GetUtcNow().UtcDateTime;
        }

        if (db.ChangeTracker.HasChanges())
        {
            // The group's ETag covers its options.
            db.Entry(group).Property(row => row.UpdatedAtUtc).IsModified = true;
        }

        await edit.SaveAsync(cancellationToken);
        var response = ModifierGroupResponse.From(group, edit.Currency, kept);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ArchiveAsync(
        Guid modifierGroupId, DemoDbContext db, ITenantContext tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, modifierGroupId, cancellationToken) is not { } group)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, group.RowVersion, Thing) is { } version)
        {
            return version;
        }

        if (edit.TextLocked)
        {
            return MenuEdit.RowsRefused();
        }

        var now = time.GetUtcNow().UtcDateTime;
        group.ArchivedAtUtc = now;
        foreach (var option in await OptionsAsync(db, modifierGroupId, cancellationToken))
        {
            option.ArchivedAtUtc = now;
        }

        db.MenuItemModifierGroups.RemoveRange(await db.MenuItemModifierGroups.AsTracking().Where(link => link.ModifierGroupId == modifierGroupId).ToListAsync(cancellationToken));
        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static Task<ModifierGroup?> FindAsync(DemoDbContext db, Guid modifierGroupId, CancellationToken cancellationToken) =>
        db.ModifierGroups.AsTracking().SingleOrDefaultAsync(group => group.Id == modifierGroupId, cancellationToken);

    private static Task<List<ModifierOption>> OptionsAsync(DemoDbContext db, Guid modifierGroupId, CancellationToken cancellationToken) =>
        db.ModifierOptions.AsTracking().Where(option => option.ModifierGroupId == modifierGroupId).ToListAsync(cancellationToken);

    /// <summary>Copies the request onto the group and its options, adding the new ones, and returns the options it keeps.</summary>
    private static List<ModifierOption> Apply(DemoDbContext db, ModifierGroup group, List<ModifierOption> options, ModifierGroupRequest request)
    {
        group.Name = MenuText.Clean(request.Name)!;
        group.KitchenName = MenuText.Clean(request.KitchenName);
        group.MinSelections = request.MinSelections!.Value;
        group.MaxSelections = request.MaxSelections;
        group.FreeSelections = request.FreeSelections;
        var kept = new List<ModifierOption>();
        foreach (var (index, wanted) in request.Options!.Index())
        {
            var option = options.SingleOrDefault(row => row.Id == wanted.Id);
            if (option is null)
            {
                option = new ModifierOption { ModifierGroupId = group.Id, Name = MenuText.Clean(wanted.Name)! };
                db.ModifierOptions.Add(option);
            }

            option.Name = MenuText.Clean(wanted.Name)!;
            option.PriceDelta = wanted.PriceDelta!.Amount;
            option.TaxCategoryId = wanted.TaxCategoryId;
            option.LinkedMenuItemId = wanted.LinkedMenuItemId;
            option.IsDefault = wanted.IsDefault;
            option.SortOrder = index;
            kept.Add(option);
        }

        return kept;
    }

    private static async Task<Dictionary<string, string[]>> ProblemsAsync(
        DemoDbContext db, MenuEdit edit, ModifierGroupRequest request, List<ModifierOption> existing, List<ItemLimits> uses, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        void Refuse(string field, string? problem)
        {
            if (problem is not null)
            {
                errors.TryAdd(field, [problem]);
            }
        }

        Refuse(nameof(request.Name), MenuText.NameProblem(request.Name, ModifierGroup.MaxNameLength));
        Refuse(nameof(request.KitchenName), MenuText.Clean(request.KitchenName)?.Length > ModifierGroup.MaxNameLength
            ? $"Enter a kitchen name of up to {ModifierGroup.MaxNameLength} characters."
            : null);
        if (request.Options is not { Count: > 0 and <= MenuLimits.OptionsPerGroup } options || options.Any(option => option is null))
        {
            Refuse(nameof(request.Options), $"Add between 1 and {MenuLimits.OptionsPerGroup} options.");
            return errors;
        }

        var taxCategoryIds = await db.TaxCategories.Select(category => category.Id).ToListAsync(cancellationToken);
        var linkedIds = options.Select(option => option.LinkedMenuItemId).OfType<Guid>().Distinct().ToList();
        var parts = await db.MenuItems.Where(item => linkedIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Kind, cancellationToken);
        var notCombo = uses.Find(item => item.Kind != MenuItemKind.Combo);
        var savedLinks = existing.ToDictionary(option => option.Id, option => option.LinkedMenuItemId);
        var left = existing.Select(option => option.Id).ToHashSet();
        foreach (var (index, option) in options.Index())
        {
            var field = $"{nameof(request.Options)}[{index}]";
            Refuse($"{field}.{nameof(option.Id)}", option.Id is { } id && !left.Remove(id) ? "List each of the group's options at most once." : null);
            Refuse($"{field}.{nameof(option.Name)}", MenuText.NameProblem(option.Name, ModifierOption.MaxNameLength));
            Refuse($"{field}.{nameof(option.PriceDelta)}", edit.PriceProblem(option.PriceDelta));
            Refuse($"{field}.{nameof(option.TaxCategoryId)}", option.TaxCategoryId is { } taxCategoryId && !taxCategoryIds.Contains(taxCategoryId)
                ? "Choose one of the restaurant's tax categories, or none."
                : option is { TaxCategoryId: not null, LinkedMenuItemId: not null } ? "A menu item brings its own tax category."
                : null);
            Refuse($"{field}.{nameof(option.LinkedMenuItemId)}", option.LinkedMenuItemId is not { } linkedId ? null
                : option.Id is { } savedId && savedLinks.GetValueOrDefault(savedId) == linkedId ? null
                : !parts.TryGetValue(linkedId, out var kind) ? "This item is no longer on the menu. Choose another."
                : kind == MenuItemKind.Combo ? "A combo can't be a part of a combo."
                : notCombo is not null ? $"{notCombo.Name} offers this group and isn't a combo, so its options can't be menu items."
                : null);
        }

        if (request.MinSelections is not { } min)
        {
            Refuse(nameof(request.MinSelections), "Enter 0 or more.");
            return errors;
        }

        var defaults = options.Count(option => option.IsDefault);
        if (SelectionLimits.Problem(min, request.MaxSelections, options.Count, defaults) is { } problem)
        {
            Refuse(problem.Field, problem.Message);
        }
        else if (uses.Find(item => SelectionLimits.Problem(item.Min ?? min, item.Max ?? request.MaxSelections, options.Count, defaults) is not null) is { } item)
        {
            Refuse(nameof(request.MinSelections), $"This doesn't fit {item.Name}'s own limits for the group. Change them first.");
        }

        Refuse(nameof(request.FreeSelections), request.FreeSelections < 0 || request.FreeSelections > (request.MaxSelections ?? options.Count)
            ? "Enter no more than a customer can choose."
            : null);
        return errors;
    }

    /// <summary>An item that offers the group, and its own limits for it.</summary>
    private sealed record ItemLimits(string Name, MenuItemKind Kind, int? Min, int? Max);
}

/// <summary>A modifier group as it should be, with every option. Fields are nullable so an unknown group answers 404 first.</summary>
public sealed record ModifierGroupRequest
{
    /// <summary>What customers see, such as Choose a side; up to 60 characters. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }

    /// <summary>What the kitchen sees; up to 60 characters, or empty to use the name.</summary>
    [VisitorText("a name")]
    public string? KitchenName { get; init; }

    /// <summary>The fewest options to choose; above 0 makes a choice required. Required.</summary>
    public int? MinSelections { get; init; }

    /// <summary>The most options to choose; null for any number.</summary>
    public int? MaxSelections { get; init; }

    /// <summary>How many choices are free before options add their price.</summary>
    public int FreeSelections { get; init; }

    /// <summary>Every option, in order; 1 to 30. Required.</summary>
    public IReadOnlyList<ModifierOptionRequest>? Options { get; init; }
}

/// <summary>One option of a modifier group.</summary>
public sealed record ModifierOptionRequest
{
    /// <summary>The option to change; null adds one.</summary>
    public Guid? Id { get; init; }

    /// <summary>What customers see, such as Onion rings; up to 60 characters. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }

    /// <summary>What it adds to the item's price, from 0 to 10,000. Required.</summary>
    public Money? PriceDelta { get; init; }

    /// <summary>Its own tax category; null uses the item's, and must be null for a part.</summary>
    public Guid? TaxCategoryId { get; init; }

    /// <summary>The standard item it stands for in a combo; null for a plain choice. Only combos can offer such a group.</summary>
    public Guid? LinkedMenuItemId { get; init; }

    /// <summary>Chosen until the customer changes it.</summary>
    public bool IsDefault { get; init; }
}
