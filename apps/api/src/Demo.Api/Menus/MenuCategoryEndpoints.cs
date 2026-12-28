using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Text;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>The menu's categories, and the order of the menu.</summary>
internal static class MenuCategoryEndpoints
{
    private const string Thing = "category";

    public static void Map(RouteGroupBuilder menu)
    {
        var categories = menu.MapGroup("/categories").RequirePermission(Permissions.Menus.Write).RequireAllStores();
        categories.MapPost("/", AddAsync)
            .WithSummary("Add a category")
            .WithDescription("Adds an empty category at the end of the menu. Refused in a shared demo restaurant, and when the menu has 10 categories.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        categories.MapPut("/{categoryId:guid}", RenameAsync)
            .WithSummary("Rename a category")
            .WithDescription("Needs If-Match with the category's ETag. Refused in a shared demo restaurant.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        categories.MapDelete("/{categoryId:guid}", ArchiveAsync)
            .WithSummary("Archive a category")
            .WithDescription("Takes the category off the menu; its items stay, in their other categories or in none. Needs If-Match with the category's ETag. Refused in a shared demo restaurant.")
            .RequiresIfMatch()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        categories.MapPut("/{categoryId:guid}/item-order", OrderItemsAsync)
            .WithSummary("Put a category's items in order")
            .WithDescription("Send every item in the category once, in the new order; anything else answers 409. Needs If-Match with the category's itemOrderEtag.")
            .RequiresIfMatch()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        menu.MapPut("/category-order", OrderAsync)
            .RequirePermission(Permissions.Menus.Write)
            .RequireAllStores()
            .WithSummary("Put the categories in order")
            .WithDescription("Send every category once, in the new order; anything else answers 409. Needs If-Match with the menu's categoryOrderEtag. Categories that move get new ETags, so read the menu again before changing one.")
            .RequiresIfMatch()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Created<CategoryResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        CategoryRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (edit.TextLocked)
        {
            return MenuEdit.RowsRefused();
        }

        if (MenuText.NameProblem(request.Name, Category.MaxNameLength) is { } problem)
        {
            return ApiProblems.Validation(nameof(CategoryRequest.Name), [problem]);
        }

        var places = await db.Categories.Select(row => row.SortOrder).ToListAsync(cancellationToken);
        if (places.Count >= MenuLimits.Categories)
        {
            return MenuEdit.Full(MenuLimits.Categories, "categories");
        }

        var category = new Category
        {
            MenuId = await db.Menus.Where(menu => menu.Name == Menu.MainName).Select(menu => menu.Id).SingleAsync(cancellationToken),
            Name = MenuText.Clean(request.Name)!,
            SortOrder = places.DefaultIfEmpty(-1).Max() + 1,
        };
        db.Categories.Add(category);
        await edit.SaveAsync(cancellationToken);
        var response = CategoryResponse.From(category, []);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/backoffice/menu/categories/{category.Id}", response);
    }

    private static async Task<Results<Ok<CategoryResponse>, ValidationProblem, ProblemHttpResult>> RenameAsync(
        Guid categoryId, CategoryRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, categoryId, cancellationToken) is not { } category)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, category.RowVersion, Thing) is { } version)
        {
            return version;
        }

        if (MenuText.NameProblem(request.Name, Category.MaxNameLength) is { } problem)
        {
            return ApiProblems.Validation(nameof(CategoryRequest.Name), [problem]);
        }

        var name = MenuText.Clean(request.Name)!;
        if (edit.TextLocked && name != category.Name)
        {
            return MenuEdit.TextRefused();
        }

        category.Name = name;
        await edit.SaveAsync(cancellationToken);
        var itemIds = await db.CategoryItems.Where(link => link.CategoryId == categoryId)
            .OrderBy(link => link.SortOrder).ThenBy(link => link.MenuItemId)
            .Select(link => link.MenuItemId)
            .ToListAsync(cancellationToken);
        var response = CategoryResponse.From(category, itemIds);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ArchiveAsync(
        Guid categoryId, DemoDbContext db, ITenantContext tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, categoryId, cancellationToken) is not { } category)
        {
            return MenuEdit.NotFound(Thing);
        }

        if (MenuEdit.VersionProblem(context, category.RowVersion, Thing) is { } version)
        {
            return version;
        }

        if (edit.TextLocked)
        {
            return MenuEdit.RowsRefused();
        }

        category.ArchivedAtUtc = time.GetUtcNow().UtcDateTime;
        db.CategoryItems.RemoveRange(await db.CategoryItems.AsTracking().Where(link => link.CategoryId == categoryId).ToListAsync(cancellationToken));
        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> OrderAsync(
        CategoryOrderRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        var current = await db.Categories.AsTracking()
            .OrderBy(category => category.SortOrder).ThenBy(category => category.Id)
            .ToListAsync(cancellationToken);
        if (MenuEdit.VersionProblem(context, ETags.VersionOf(current.Select(category => category.Id)), "category order") is { } version)
        {
            return version;
        }

        if (request.CategoryIds is not { } order)
        {
            return ApiProblems.Validation(nameof(CategoryOrderRequest.CategoryIds), ["List every category once."]);
        }

        var categories = current.ToDictionary(category => category.Id);
        if (!IsWhole(order, categories.Keys))
        {
            return MenuEdit.OrderChanged("categories");
        }

        foreach (var (index, id) in order.Index())
        {
            categories[id].SortOrder = index;
        }

        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> OrderItemsAsync(
        Guid categoryId, ItemOrderRequest request, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        await using var edit = await MenuEdit.BeginAsync(db, tenant, cancellationToken);
        if (await FindAsync(db, categoryId, cancellationToken) is null)
        {
            return MenuEdit.NotFound(Thing);
        }

        var current = await db.CategoryItems.AsTracking().Where(link => link.CategoryId == categoryId)
            .OrderBy(link => link.SortOrder).ThenBy(link => link.MenuItemId)
            .ToListAsync(cancellationToken);
        if (MenuEdit.VersionProblem(context, ETags.VersionOf(current.Select(link => link.MenuItemId)), "item order") is { } version)
        {
            return version;
        }

        if (request.ItemIds is not { } order)
        {
            return ApiProblems.Validation(nameof(ItemOrderRequest.ItemIds), ["List every item in the category once."]);
        }

        var links = current.ToDictionary(link => link.MenuItemId);
        if (!IsWhole(order, links.Keys))
        {
            return MenuEdit.OrderChanged("items in this category");
        }

        foreach (var (index, id) in order.Index())
        {
            links[id].SortOrder = index;
        }

        await edit.SaveAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static Task<Category?> FindAsync(DemoDbContext db, Guid categoryId, CancellationToken cancellationToken) =>
        db.Categories.AsTracking().SingleOrDefaultAsync(category => category.Id == categoryId, cancellationToken);

    /// <summary>Whether the order names each row exactly once and nothing else.</summary>
    private static bool IsWhole(IReadOnlyList<Guid> order, IReadOnlyCollection<Guid> rows) =>
        order.Count == rows.Count && order.ToHashSet().SetEquals(rows);
}

/// <summary>A category's name.</summary>
public sealed record CategoryRequest
{
    /// <summary>What customers see, such as Burgers; up to 60 characters. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }
}

/// <summary>The categories in their new order.</summary>
public sealed record CategoryOrderRequest
{
    /// <summary>Every category once. Required.</summary>
    public IReadOnlyList<Guid>? CategoryIds { get; init; }
}

/// <summary>A category's items in their new order.</summary>
public sealed record ItemOrderRequest
{
    /// <summary>Every item in the category once. Required.</summary>
    public IReadOnlyList<Guid>? ItemIds { get; init; }
}
