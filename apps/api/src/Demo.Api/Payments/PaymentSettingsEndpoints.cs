using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Payments;

/// <summary>
/// The restaurant's payment settings in the back office (D1.12d, D10.1): the platform account for its market and, for
/// each store the member works in, the methods each order source takes, tips, the delivery fee and a surcharge.
/// <c>settings.read</c> reads them; <c>payments.settings.write</c>, which is sensitive and so never in a support
/// session's set (D1.2k), changes them. The demo's shared restaurants are read-only.
/// </summary>
internal static partial class PaymentSettingsEndpoints
{
    internal const string Notice = "Demo: payments go to the platform's test account. In production each restaurant would connect its own Stripe account.";

    private const string NoPermissionReason = "Your role can't change payment settings.";
    private const string SharedTenantReason = "This is a shared demo restaurant, so its payment settings can't be changed.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var payments = backoffice.MapGroup("/payments")
            .WithTags("Payments")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        payments.MapGet("/", GetAsync)
            .RequirePermission(Permissions.Settings.Read)
            .WithSummary("This restaurant's payment settings")
            .WithDescription("The platform payment account for the restaurant's market and the settings of the stores you work in, with whether you can change them. A store nobody has saved "
                + "settings for shows the defaults.");
        payments.MapPut("/stores/{storeId:guid}", UpdateAsync)
            .RequirePermission(Permissions.Payments.SettingsWrite)
            .WithSummary("Change a store's payment settings")
            .WithDescription("Needs payments.settings.write and If-Match with the store's ETag; a store nobody has saved settings for has its own ETag from the list. The storefront "
                + "always takes cards. A surcharge applies on Sundays, on the listed dates or both, by the store's own calendar. Read-only in a shared demo restaurant.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Ok<PaymentSettingsResponse>> GetAsync(
        DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        var restaurant = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Join(db.PaymentAccounts, row => row.Market, account => account.Market, (row, account) => new { row.IsSeeded, row.Currency, Account = account })
            .SingleAsync(cancellationToken);
        var account = restaurant.Account;
        var stores = await db.StoresOf(member).AsNoTracking()
            .OrderBy(store => store.Name)
            .ThenBy(store => store.Id)
            .Select(store => new { store.Id, store.Name })
            .ToListAsync(cancellationToken);
        var saved = await db.StorePaymentSettings.AsNoTracking().ToDictionaryAsync(settings => settings.StoreId, cancellationToken);
        var canWrite = member?.Has(Permissions.Payments.SettingsWrite) == true;
        return TypedResults.Ok(new PaymentSettingsResponse(
            new PaymentAccountResponse(account.Market, account.Provider, account.Mode, account.Currency),
            restaurant.Currency,
            Notice,
            [.. stores.Select(store => StorePaymentSettingsResponse.From(store.Id, store.Name, saved.GetValueOrDefault(store.Id)))],
            canWrite && !restaurant.IsSeeded,
            !canWrite ? NoPermissionReason : restaurant.IsSeeded ? SharedTenantReason : null));
    }

    private static async Task<Results<Ok<StorePaymentSettingsResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid storeId,
        UpdateStorePaymentSettingsRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        IAuditWriter audit,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var isSeeded = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken);
        if (isSeeded)
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedTenantReason);
        }

        var storeName = await db.StoresOf(await members.GetAsync(cancellationToken))
            .Where(store => store.Id == storeId)
            .Select(store => store.Name)
            .SingleOrDefaultAsync(cancellationToken);
        if (storeName is null)
        {
            return MemberStores.NotFound();
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the store's payment settings ETag in If-Match.");
        }

        if (Problems(request) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUntilCommitAsync(TenantMenus.LockName(tenant.TenantId!.Value), cancellationToken);
        var currency = await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.Currency).SingleAsync(cancellationToken);
        if (request.Currency != currency)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionFailed, $"The restaurant's prices are in {currency} now. Reload the settings and check the delivery fee.");
        }

        var settings = await db.StorePaymentSettings.AsTracking().SingleOrDefaultAsync(row => row.StoreId == storeId, cancellationToken);
        var expected = settings?.RowVersion ?? new byte[8];
        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(expected))
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The store's payment settings changed since you opened them. Reload them and try again.");
        }

        if (settings is null)
        {
            settings = StorePaymentSettings.Default(storeId);
            db.StorePaymentSettings.Add(settings);
        }

        settings.WebCard = request.WebCard!.Value;
        settings.WebWallets = request.WebWallets!.Value;
        settings.PosCash = request.PosCash!.Value;
        settings.PosCard = request.PosCard!.Value;
        settings.KioskCard = request.KioskCard!.Value;
        settings.TipsEnabled = request.TipsEnabled!.Value;
        settings.TipPercentages = [.. request.TipPercentages!];
        settings.DeliveryFeeMinor = request.DeliveryFeeMinor!.Value;
        settings.SurchargeName = request.Surcharge?.Name!.Trim();
        settings.SurchargePercent = request.Surcharge?.Percent ?? 0;
        settings.SurchargeOnSundays = request.Surcharge?.OnSundays ?? false;
        settings.SurchargeDates = [.. (request.Surcharge?.Dates ?? []).Order()];
        audit.Record(new AuditIntent("payments.settings_changed", nameof(StorePaymentSettings), settings.Id.ToString("D")));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, "Someone saved this store's payment settings at the same time. Reload them and try again.");
        }

        var response = StorePaymentSettingsResponse.From(storeId, storeName, settings);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static Dictionary<string, string[]> Problems(UpdateStorePaymentSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        Required(errors, request.WebCard, nameof(request.WebCard), "Choose whether the storefront takes cards.");
        Required(errors, request.WebWallets, nameof(request.WebWallets), "Choose whether the storefront takes wallets.");
        Required(errors, request.PosCash, nameof(request.PosCash), "Choose whether POS terminals take cash.");
        Required(errors, request.PosCard, nameof(request.PosCard), "Choose whether POS terminals take cards.");
        Required(errors, request.KioskCard, nameof(request.KioskCard), "Choose whether kiosks take cards.");
        Required(errors, request.TipsEnabled, nameof(request.TipsEnabled), "Choose whether customers are offered a tip.");
        if (request.WebCard == false)
        {
            errors[nameof(request.WebCard)] = ["The storefront always takes cards: wallets pay with one too."];
        }

        if (request.TipPercentages is not { Count: >= 1 and <= StorePaymentSettings.MaxTipPresets } tips
            || tips.Any(tip => tip is < StorePaymentSettings.MinTipPercent or > StorePaymentSettings.MaxTipPercent)
            || tips.Distinct().Count() != tips.Count)
        {
            errors[nameof(request.TipPercentages)] =
                [$"Enter one to {StorePaymentSettings.MaxTipPresets} different tips, each a whole percent from {StorePaymentSettings.MinTipPercent} to {StorePaymentSettings.MaxTipPercent}."];
        }

        if (string.IsNullOrEmpty(request.Currency))
        {
            errors[nameof(request.Currency)] = ["Send the currency the delivery fee is in."];
        }

        if (request.DeliveryFeeMinor is null or < 0 or > StorePaymentSettings.MaxDeliveryFeeMinor)
        {
            errors[nameof(request.DeliveryFeeMinor)] = ["Enter a delivery fee from 0 to 100.00."];
        }

        if (request.Surcharge is { } surcharge)
        {
            AddProblems(errors, surcharge);
        }

        return errors;
    }

    private static void AddProblems(Dictionary<string, string[]> errors, StoreSurchargeRequest surcharge)
    {
        const string Field = nameof(UpdateStorePaymentSettingsRequest.Surcharge);
        if (surcharge.Name?.Trim() is not { Length: >= 1 and <= StorePaymentSettings.MaxSurchargeNameLength })
        {
            errors[$"{Field}.{nameof(surcharge.Name)}"] = [$"Enter a name of up to {StorePaymentSettings.MaxSurchargeNameLength} characters."];
        }
        else if (!OneLine().IsMatch(surcharge.Name))
        {
            errors[$"{Field}.{nameof(surcharge.Name)}"] = [TextRules.OneLineError];
        }

        if (surcharge.Percent is not (> 0 and <= StorePaymentSettings.MaxSurchargePercent) || surcharge.Percent * 100 % 1 != 0)
        {
            errors[$"{Field}.{nameof(surcharge.Percent)}"] =
                [$"Enter a percent from 0.01 to {StorePaymentSettings.MaxSurchargePercent:0}, with up to 2 decimals."];
        }

        var dates = surcharge.Dates ?? [];
        if (dates.Count > StorePaymentSettings.MaxSurchargeDates || dates.Distinct().Count() != dates.Count)
        {
            errors[$"{Field}.{nameof(surcharge.Dates)}"] = [$"Enter up to {StorePaymentSettings.MaxSurchargeDates} different dates."];
        }
        else if (!surcharge.OnSundays && dates.Count == 0)
        {
            errors[$"{Field}.{nameof(surcharge.OnSundays)}"] = ["Choose Sundays, or add a holiday."];
        }
    }

    [GeneratedRegex($"^{TextRules.OneLine}$")]
    private static partial Regex OneLine();

    private static void Required(Dictionary<string, string[]> errors, bool? value, string field, string message)
    {
        if (value is null)
        {
            errors[field] = [message];
        }
    }
}
