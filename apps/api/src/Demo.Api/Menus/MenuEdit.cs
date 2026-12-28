using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Menus;
using Demo.Platform.Errors;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Api.Menus;

/// <summary>How much a menu can hold (D21.2).</summary>
internal static class MenuLimits
{
    public const int Categories = 10;
    public const int Items = 50;
    public const int ModifierGroups = 30;
    public const int OptionsPerGroup = 30;
    public const decimal MaxPrice = 10_000m;
}

/// <summary>
/// One change to a tenant's menu. Changes take turns, so the limits, the order and the ETag it checks still hold when it
/// saves.
/// </summary>
internal sealed class MenuEdit : IAsyncDisposable
{
    private const string TextReason = "This is a shared demo restaurant, so the text on its menu can't be changed.";
    private const string PartsReason = "This is a shared demo restaurant, so what its combos are made of can't be changed.";
    private const string RowsReason = "This is a shared demo restaurant, so this can't be added or archived.";
    private const string ItemReason = "This is a shared demo restaurant, so items are added from the preset dishes.";

    private readonly DemoDbContext _db;
    private readonly IDbContextTransaction _transaction;

    private MenuEdit(DemoDbContext db, IDbContextTransaction transaction, string currency, bool textLocked)
    {
        _db = db;
        _transaction = transaction;
        Currency = currency;
        TextLocked = textLocked;
    }

    public string Currency { get; }

    /// <summary>
    /// A shared demo restaurant: the menu's text, and which categories and modifier groups it has, stay as they are. A
    /// support session is no exception, since any visitor can open one there as the demo's platform admin.
    /// </summary>
    public bool TextLocked { get; }

    public static async Task<MenuEdit> BeginAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("A menu change needs a tenant.");
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.LockUntilCommitAsync(TenantMenus.LockName(tenantId), cancellationToken);
            var restaurant = await db.Tenants.Where(row => row.Id == tenantId).Select(row => new { row.Currency, row.IsSeeded }).SingleAsync(cancellationToken);
            return new MenuEdit(db, transaction, restaurant.Currency, restaurant.IsSeeded);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public static ProblemHttpResult TextRefused() => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, TextReason);

    public static ProblemHttpResult PartsRefused() => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, PartsReason);

    public static ProblemHttpResult RowsRefused() => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, RowsReason);

    public static ProblemHttpResult PresetsOnly() => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, ItemReason);

    public static ProblemHttpResult Full(int max, string things) =>
        ApiProblems.For(ErrorCatalogue.MenuLimitReached, $"The menu has room for {max} {things}. Archive one to add another.");

    public static ProblemHttpResult NotFound(string thing) => ApiProblems.For(ErrorCatalogue.NotFound, $"The menu has no {thing} with this id.");

    public static ProblemHttpResult OrderChanged(string things) =>
        ApiProblems.For(ErrorCatalogue.Conflict, $"The {things} changed since you opened the menu. Reload it and try again.");

    /// <summary>
    /// The answer when the request doesn't name the row's version, or null. Check it before the request's fields, since a
    /// stale copy can name rows that are gone.
    /// </summary>
    public static ProblemHttpResult? VersionProblem(HttpContext context, byte[] rowVersion, string thing) => ETags.ReadIfMatch(context.Request) switch
    {
        (IfMatchKind.Missing, _) => ApiProblems.For(ErrorCatalogue.PreconditionRequired, $"Send the {thing}'s ETag in If-Match."),
        (IfMatchKind.Version, var version) when version.AsSpan().SequenceEqual(rowVersion) => null,
        _ => ApiProblems.For(ErrorCatalogue.PreconditionFailed, $"The {thing} changed since you opened it. Reload the menu and try again."),
    };

    /// <summary>What is wrong with a price, or null. Zero is a price.</summary>
    public string? PriceProblem(Money? price) =>
        price is null ? "Enter a price."
        : price.Currency != Currency ? $"Enter the price in {Currency}."
        : price.Amount is < 0 or > MenuLimits.MaxPrice ? $"Enter a price from 0 to {MenuLimits.MaxPrice:0}."
        : null;

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        await _db.SaveChangesAsync(cancellationToken);
        await _transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync() => _transaction.DisposeAsync();
}

/// <summary>Rules for the text on a menu.</summary>
internal static class MenuText
{
    /// <summary>The text trimmed, with nothing left as null.</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static string? NameProblem(string? name, int maxLength) =>
        Clean(name) is not { } clean || clean.Length > maxLength ? $"Enter a name of up to {maxLength} characters."
        : clean.Any(char.IsControl) ? TextRules.OneLineError
        : null;
}

/// <summary>Rules for how many options a customer chooses.</summary>
internal static class SelectionLimits
{
    /// <summary>What the back office's fields hold; more than any group has to choose from.</summary>
    private const int Most = 999;

    /// <summary>The first thing that makes a group impossible to answer, with the field to fix; null when nothing does.</summary>
    public static (string Field, string Message)? Problem(int min, int? max, int options, int defaults) =>
        min < 0 ? ("MinSelections", "Enter 0 or more.")
        : max < 1 ? ("MaxSelections", "Enter 1 or more, or leave it empty for any number.")
        : max > Most ? ("MaxSelections", $"Enter up to {Most}, or leave it empty for any number.")
        : min > options ? ("MinSelections", $"The group has only {options} to choose from.")
        : max < min ? ("MaxSelections", $"A customer can't choose at least {min} and at most {max}.")
        : defaults > max ? ("Options", $"{defaults} options start chosen, but a customer can choose at most {max}.")
        : null;
}
