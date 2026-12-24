using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Api.Text;
using Demo.Data;
using Demo.Features.Ordering;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PromoCodes;

/// <summary>
/// The restaurant's promo codes (D1.10). In the demo's shared restaurants visitors can add codes of their own, checked for
/// text others shouldn't read; the ones the demo came with stay as they are, since the tour uses them (D21.1).
/// </summary>
internal static class PromoCodeEndpoints
{
    private const string SwitchedOffReason = "Promo codes are switched off for this restaurant. Ask us to switch them back on.";
    private const string SupportReason = "This support session can only look.";
    private const string AllStoresReason = "Promo codes work in the whole restaurant, so changing them needs access to every store.";
    private const string OwnCodeReason = "This code came with the shared demo restaurant, so it can't be changed. Add one of your own.";

    /// <summary>The turn that changes to a restaurant's codes, or to the currency of their amounts, take.</summary>
    public static string LockName(Guid tenantId) => $"promo-codes:{tenantId}";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var codes = backoffice.MapGroup("/promo-codes").WithTags("Promo codes").RequirePermission(Permissions.Discounts.Manage);
        codes.MapGet("/", ListAsync)
            .WithSummary("The restaurant's promo codes")
            .WithDescription("Each code with what it takes off, its limits, and how many orders used it. An order that is cancelled or expires doesn't count.");
        codes.MapPost("/", AddAsync)
            .RequireAllStores()
            .WithSummary("Add a promo code")
            .WithDescription("Takes a percent or an amount off the items of a whole order. Refused when the restaurant has 20 codes.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        Change(codes.MapPut("/{promoCodeId:guid}", UpdateAsync))
            .WithSummary("Change a promo code")
            .WithDescription("Send everything it asks for: what is left out no longer applies. Needs If-Match with the code's ETag. Placed orders keep their discount.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem();
        Change(codes.MapDelete("/{promoCodeId:guid}", ArchiveAsync))
            .WithSummary("Archive a promo code")
            .WithDescription("It stops working at once and can be made again. Needs If-Match with the code's ETag. Placed orders keep their discount.");
    }

    private static RouteHandlerBuilder Change(RouteHandlerBuilder endpoint) => endpoint
        .RequireAllStores()
        .RequiresIfMatch()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status412PreconditionFailed)
        .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Ok<PromoCodesResponse>> ListAsync(
        DemoDbContext db, ITenantContext tenant, IMemberAccessProvider members, PromoCodeUses uses, HttpContext context, CancellationToken cancellationToken)
    {
        var restaurant = await RestaurantAsync(db, tenant, cancellationToken);
        var codes = await db.PromoCodes.AsNoTracking().OrderBy(code => code.Code).ToListAsync(cancellationToken);
        var used = await uses.CountAsync(cancellationToken);
        var reason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : (await members.GetAsync(cancellationToken))?.Stores.AllStores != true ? AllStoresReason
            : restaurant.IsOff ? SwitchedOffReason
            : null;
        return TypedResults.Ok(new PromoCodesResponse(
            [.. codes.Select(code => PromoCodeResponse.From(code, used.GetValueOrDefault(code.Id), restaurant.IsShared))],
            restaurant.Currency,
            reason is null,
            reason));
    }

    private static async Task<Results<Created<PromoCodeResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        PromoCodeRequest request, DemoDbContext db, ITenantContext tenant, ITextFilter filter, HttpContext context, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var restaurant = await LockedAsync(db, tenant, cancellationToken);
        if (restaurant.IsOff)
        {
            return SwitchedOff();
        }

        if (await ProblemsAsync(db, filter, restaurant, null, request, cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (await db.PromoCodes.CountAsync(cancellationToken) >= PromoCode.MaxPerTenant)
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, $"A restaurant has room for {PromoCode.MaxPerTenant} promo codes. Archive one to add another.");
        }

        var code = new PromoCode { Code = PromoCode.Clean(request.Code)!, Currency = restaurant.Currency };
        request.Apply(code);
        db.PromoCodes.Add(code);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var response = PromoCodeResponse.From(code, 0, restaurant.IsShared);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/backoffice/promo-codes/{code.Id}", response);
    }

    private static async Task<Results<Ok<PromoCodeResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid promoCodeId,
        PromoCodeRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        ITextFilter filter,
        PromoCodeUses uses,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var restaurant = await LockedAsync(db, tenant, cancellationToken);
        var (code, refused) = await FindAsync(db, restaurant, promoCodeId, context, cancellationToken);
        if (code is null)
        {
            return refused!;
        }

        if (await ProblemsAsync(db, filter, restaurant, promoCodeId, request, cancellationToken) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        code.Code = PromoCode.Clean(request.Code)!;
        code.Currency = restaurant.Currency;
        request.Apply(code);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var response = PromoCodeResponse.From(code, (await uses.CountAsync(cancellationToken)).GetValueOrDefault(code.Id), restaurant.IsShared);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ArchiveAsync(
        Guid promoCodeId, DemoDbContext db, ITenantContext tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var restaurant = await LockedAsync(db, tenant, cancellationToken);
        var (code, refused) = await FindAsync(db, restaurant, promoCodeId, context, cancellationToken);
        if (code is null)
        {
            return refused!;
        }

        code.ArchivedAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>The code to change, tracked, once the change is allowed and made to the version there now.</summary>
    private static async Task<(PromoCode? Code, ProblemHttpResult? Refused)> FindAsync(
        DemoDbContext db, Restaurant restaurant, Guid promoCodeId, HttpContext context, CancellationToken cancellationToken)
    {
        if (await db.PromoCodes.AsTracking().SingleOrDefaultAsync(row => row.Id == promoCodeId, cancellationToken) is not { } code)
        {
            return (null, ApiProblems.For(ErrorCatalogue.NotFound, "The restaurant has no promo code with this id."));
        }

        if (restaurant.IsOff)
        {
            return (null, SwitchedOff());
        }

        if (!PromoCodeResponse.CanBeChanged(code, restaurant.IsShared))
        {
            return (null, ApiProblems.For(ErrorCatalogue.DemoActionBlocked, OwnCodeReason));
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        return kind == IfMatchKind.Missing ? (null, ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the code's ETag in If-Match."))
            : kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(code.RowVersion)
                ? (null, ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The code changed since you opened it. Reload the codes and try again."))
            : (code, null);
    }

    private static ProblemHttpResult SwitchedOff() => ApiProblems.For(ErrorCatalogue.FeatureOff, SwitchedOffReason);

    /// <summary>The restaurant, with every other change to its codes held off until the transaction ends.</summary>
    private static async Task<Restaurant> LockedAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        await db.LockUntilCommitAsync(LockName(tenant.TenantId!.Value), cancellationToken);
        return await RestaurantAsync(db, tenant, cancellationToken);
    }

    private static Task<Restaurant> RestaurantAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken) => db.Tenants
        .Where(row => row.Id == tenant.TenantId)
        .Select(row => new Restaurant(row.Currency, row.IsSeeded, row.DisabledFeatures.Contains(TenantFeatures.PromoCodes)))
        .SingleAsync(cancellationToken);

    private static async Task<Dictionary<string, string[]>> ProblemsAsync(
        DemoDbContext db, ITextFilter filter, Restaurant restaurant, Guid? promoCodeId, PromoCodeRequest request, CancellationToken cancellationToken)
    {
        var errors = request.Problems(restaurant.Currency);
        if (PromoCode.Clean(request.Code) is not { } code)
        {
            return errors;
        }

        if (restaurant.IsShared && SharedText.Check(filter, code, "a code").Error is { } unfit)
        {
            errors[nameof(request.Code)] = [unfit];
        }
        else if (await db.PromoCodes.AnyAsync(row => row.Id != promoCodeId && row.Code == code, cancellationToken))
        {
            errors[nameof(request.Code)] = ["There's already a code like this."];
        }

        return errors;
    }

    private sealed record Restaurant(string Currency, bool IsShared, bool IsOff);
}

/// <summary>The restaurant's promo codes.</summary>
/// <param name="PromoCodes">The codes, by name.</param>
/// <param name="Currency">The currency of their amounts.</param>
/// <param name="CanChange">Whether you can add codes, and change those that allow it.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside them; null when you can.</param>
public sealed record PromoCodesResponse(IReadOnlyList<PromoCodeResponse> PromoCodes, string Currency, bool CanChange, string? ReadOnlyReason);

/// <summary>A promo code: a percent or an amount off the items of a whole order.</summary>
/// <param name="Id">The code's id.</param>
/// <param name="Code">What customers type, in any case.</param>
/// <param name="Percent">The percent off; null when it takes an amount off.</param>
/// <param name="AmountOff">The amount off; null when it takes a percent off.</param>
/// <param name="MinimumOrder">What the items must come to before the discount; null for no minimum.</param>
/// <param name="StartsOn">The first day it works, on each store's calendar; null when it has none.</param>
/// <param name="EndsOn">The last day it works, on each store's calendar; null when it has none.</param>
/// <param name="MaxUses">How many orders can use it; null for any number.</param>
/// <param name="Used">How many orders used it, or hold a use while they wait for their payment.</param>
/// <param name="CanChange">Whether this code can change; false for one that came with a shared demo restaurant.</param>
/// <param name="Etag">The version to send in If-Match when changing it.</param>
public sealed record PromoCodeResponse(
    Guid Id,
    string Code,
    int? Percent,
    Money? AmountOff,
    Money? MinimumOrder,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    int? MaxUses,
    int Used,
    bool CanChange,
    string Etag)
{
    internal static PromoCodeResponse From(PromoCode code, int used, bool isShared) => new(
        code.Id,
        code.Code,
        code.Percent,
        code.AmountMinor is { } off ? Money.FromMinor(off, code.Currency) : null,
        code.MinimumMinor is { } minimum ? Money.FromMinor(minimum, code.Currency) : null,
        code.StartsOn,
        code.EndsOn,
        code.MaxUses,
        used,
        CanBeChanged(code, isShared),
        ETags.For(code.RowVersion));

    /// <summary>Nobody on the staff made the codes that the demo came with.</summary>
    internal static bool CanBeChanged(PromoCode code, bool isShared) => !isShared || code.CreatedBy is not null;
}

/// <summary>What a promo code is and asks for.</summary>
public sealed record PromoCodeRequest
{
    /// <summary>3 to 40 letters, digits and hyphens. Required.</summary>
    [VisitorText("a code")]
    public string? Code { get; init; }

    /// <summary>The percent off, from 1 to 99. Send this or an amount.</summary>
    public int? Percent { get; init; }

    /// <summary>The amount off, up to 750.00: 75000 in cents. Send this or a percent.</summary>
    public Money? AmountOff { get; init; }

    /// <summary>What the items must come to before the discount; null for no minimum.</summary>
    public Money? MinimumOrder { get; init; }

    /// <summary>The first day it works; null for at once.</summary>
    public DateOnly? StartsOn { get; init; }

    /// <summary>The last day it works; null for no end.</summary>
    public DateOnly? EndsOn { get; init; }

    /// <summary>How many orders can use it, up to 100,000; null for any number.</summary>
    public int? MaxUses { get; init; }

    /// <summary>What is wrong with it by field.</summary>
    internal Dictionary<string, string[]> Problems(string currency)
    {
        var errors = new Dictionary<string, string[]>();
        if (PromoCode.Clean(Code) is null)
        {
            errors[nameof(Code)] = [$"Use {PromoCode.MinCodeLength} to {OrderDiscount.MaxCodeLength} letters, digits and hyphens."];
        }

        if (Percent is null == AmountOff is null)
        {
            errors[nameof(Percent)] = ["Send a percent or an amount."];
        }
        else if (Percent is < 1 or > PromoCode.MaxPercent)
        {
            errors[nameof(Percent)] = [$"Enter a whole number from 1 to {PromoCode.MaxPercent}."];
        }
        else if (AmountOff is not null && AmountProblem(AmountOff, currency) is { } offProblem)
        {
            errors[nameof(AmountOff)] = [offProblem];
        }

        if (MinimumOrder is not null && AmountProblem(MinimumOrder, currency) is { } minimumProblem)
        {
            errors[nameof(MinimumOrder)] = [minimumProblem];
        }

        if (EndsOn < StartsOn)
        {
            errors[nameof(EndsOn)] = ["The last day can't be before the first."];
        }

        if (MaxUses is < 1 or > PromoCode.MaxUsesLimit)
        {
            errors[nameof(MaxUses)] = [$"Enter a whole number from 1 to {PromoCode.MaxUsesLimit}."];
        }

        return errors;
    }

    internal void Apply(PromoCode code)
    {
        code.Percent = Percent;
        code.AmountMinor = AmountOff?.Minor;
        code.MinimumMinor = MinimumOrder?.Minor;
        code.StartsOn = StartsOn;
        code.EndsOn = EndsOn;
        code.MaxUses = MaxUses;
    }

    private static string? AmountProblem(Money amount, string currency) =>
        amount.Currency != currency || amount.Minor is < 1 or > PromoCode.MaxAmountMinor
            ? $"Enter an amount from 0.01 to {Money.FromMinor(PromoCode.MaxAmountMinor, currency).Amount:0} in {currency}."
            : null;
}
