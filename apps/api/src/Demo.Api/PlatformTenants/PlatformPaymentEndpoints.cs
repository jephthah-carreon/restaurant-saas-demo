using Demo.Api.Errors;
using Demo.Api.Payments;
using Demo.Api.PlatformAuth;
using Demo.Data;
using Demo.Platform.Errors;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformTenants;

/// <summary>A tenant's payment account and each store's payment settings, for platform staff to look at (D10.1, D1.12d).</summary>
internal static class PlatformPaymentEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        platform.MapGet("/tenants/{tenantId:guid}/payments", GetAsync)
            .WithTags("Payments")
            .RequirePlatformStaff()
            .WithSummary("A tenant's payment settings")
            .WithDescription("The platform payment account for the tenant's market, with the names its keys are kept under (never the keys), and each store's payment settings.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<PlatformPaymentSettingsResponse>, ProblemHttpResult>> GetAsync(
        Guid tenantId, DemoDbContext db, CancellationToken cancellationToken)
    {
        var found = await db.Tenants
            .Where(tenant => tenant.Id == tenantId && tenant.Status != TenantStatus.Deleted)
            .Join(db.PaymentAccounts, tenant => tenant.Market, account => account.Market, (tenant, account) => new { tenant.Currency, Account = account })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");
        }

        var stores = await db.Stores.IgnoreTenantFilter().AsNoTracking()
            .Where(store => store.TenantId == tenantId)
            .OrderBy(store => store.Name)
            .ThenBy(store => store.Id)
            .Select(store => new { store.Id, store.Name })
            .ToListAsync(cancellationToken);
        var saved = await db.StorePaymentSettings.IgnoreTenantFilter().AsNoTracking()
            .Where(settings => settings.TenantId == tenantId)
            .ToDictionaryAsync(settings => settings.StoreId, cancellationToken);
        return TypedResults.Ok(new PlatformPaymentSettingsResponse(
            PlatformPaymentAccountResponse.From(found.Account),
            found.Currency,
            PaymentSettingsEndpoints.Notice,
            [.. stores.Select(store => StorePaymentSettingsResponse.From(store.Id, store.Name, saved.GetValueOrDefault(store.Id)))]));
    }
}

/// <summary>A tenant's payment account and its stores' payment settings.</summary>
/// <param name="Account">The platform account for the tenant's market.</param>
/// <param name="Currency">The tenant's currency, which amounts such as the delivery fee are in.</param>
/// <param name="Notice">What the demo does with payments.</param>
/// <param name="Stores">Each store's settings, by name.</param>
public sealed record PlatformPaymentSettingsResponse(PlatformPaymentAccountResponse Account, string Currency, string Notice, IReadOnlyList<StorePaymentSettingsResponse> Stores);

/// <summary>A platform payment account as platform staff see it: where its keys are kept, never the keys.</summary>
/// <param name="Market">The market the account serves.</param>
/// <param name="Provider">The payment provider.</param>
/// <param name="ProviderAccountId">The account's id at the provider.</param>
/// <param name="Mode">Test or live payments.</param>
/// <param name="Currency">The account's default ISO 4217 code.</param>
/// <param name="ApiVersion">The provider API version the platform is pinned to.</param>
/// <param name="SecretKeyRef">The configuration key the secret API key is kept under.</param>
/// <param name="WebhookSecretRef">The configuration key the webhook signing secret is kept under.</param>
public sealed record PlatformPaymentAccountResponse(
    Market Market, string Provider, string ProviderAccountId, PaymentMode Mode, string Currency, string ApiVersion, string SecretKeyRef, string WebhookSecretRef)
{
    internal static PlatformPaymentAccountResponse From(PaymentAccount account) => new(
        account.Market, account.Provider, account.ProviderAccountId, account.Mode, account.Currency, account.ApiVersion, account.SecretKeyRef, account.WebhookSecretRef);
}
