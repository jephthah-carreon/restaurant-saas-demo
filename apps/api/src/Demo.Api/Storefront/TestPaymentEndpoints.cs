using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Features.Payments;
using Demo.Platform.Errors;
using Demo.Platform.Payments;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Storefront;

/// <summary>
/// Pays an order with the test provider, in the place of a real provider's own page and webhook (D22.2). It answers 404
/// wherever another provider takes the payments.
/// </summary>
internal static class TestPaymentEndpoints
{
    private const string SecretEnd = "_secret";

    /// <summary>How often it tries when another payment changes the same customer at the same moment.</summary>
    private const int Tries = 5;

    public static void Map(RouteGroupBuilder storefront) =>
        storefront.MapGroup("/test-payments").WithTags("Checkout").MapPost("/", PayAsync)
            .AllowAnonymousAccess()
            .WithSummary("Pay with the test provider")
            .WithDescription("Takes no money: a card that is approved marks the order paid, as a real provider's webhook does. 404 where a real provider takes the payments.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<TestPaymentResponse>, ValidationProblem, ProblemHttpResult>> PayAsync(
        string storeSlug,
        TestPaymentRequest request,
        IPaymentGateway gateway,
        PaymentEvents events,
        DemoDbContext db,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (gateway.Provider != PaymentProviders.Test)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "Test payments are off.");
        }

        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        if (await FindAsync(db, store.Id, request.ClientSecret!, cancellationToken) is not { } payment)
        {
            return ApiProblems.Validation(nameof(request.ClientSecret), ["There's no such payment."]);
        }

        if (request.Approve is { } approve && payment.State == PaymentState.Pending)
        {
            PaymentEvent[] happened = approve
                ?
                [
                    new PaymentMethodUsed($"test_evt_card_{payment.Id:N}", payment.ProviderId, payment.TenantId, payment.OrderId, "card", "visa", "4242"),
                    new PaymentSucceeded(
                        $"test_evt_paid_{payment.Id:N}", payment.ProviderId, payment.TenantId, payment.OrderId, payment.Amount, payment.Currency, time.GetUtcNow().UtcDateTime),
                ]
                : [new PaymentDeclined($"test_evt_declined_{Guid.NewGuid():N}", payment.ProviderId, payment.TenantId, payment.OrderId)];
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    // An event that was handled in an earlier try is skipped.
                    foreach (var one in happened)
                    {
                        await events.HandleAsync(PaymentProviders.Test, PaymentProviders.Test, one, ReadOnlyMemory<byte>.Empty, cancellationToken);
                    }

                    break;
                }
                catch (Exception exception) when (attempt < Tries && exception.IsLostRace())
                {
                    db.ChangeTracker.Clear();
                    if ((await FindAsync(db, store.Id, request.ClientSecret!, cancellationToken))?.State != PaymentState.Pending)
                    {
                        break;
                    }
                }
                catch (Exception exception) when (exception.IsLostRace())
                {
                    return ApiProblems.For(ErrorCatalogue.Conflict, "The order was changed by another request. Try again.");
                }
            }
        }

        var now = await FindAsync(db, store.Id, request.ClientSecret!, cancellationToken);
        return TypedResults.Ok(new TestPaymentResponse(now!.State));
    }

    private static Task<Found?> FindAsync(DemoDbContext db, Guid storeId, string clientSecret, CancellationToken cancellationToken)
    {
        var id = clientSecret.EndsWith(SecretEnd, StringComparison.Ordinal) ? clientSecret[..^SecretEnd.Length] : null;
        return db.Orders
            .Where(order => order.StoreId == storeId)
            .SelectMany(
                order => order.Payments.Where(payment => payment.Provider == PaymentProviders.Test && payment.ProviderPaymentId == id && id != null),
                (order, payment) => new Found(
                    payment.Id, payment.ProviderPaymentId!, payment.TenantId, order.Id, payment.AmountMinor, order.Currency, payment.Status))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private sealed record Found(Guid Id, string ProviderId, Guid TenantId, Guid OrderId, long Amount, string Currency, PaymentState State);
}

/// <summary>What the test provider should do with a payment.</summary>
public sealed record TestPaymentRequest
{
    /// <summary>The payment's client secret, as the order was answered with. Required.</summary>
    [Required, MaxLength(200)]
    public string? ClientSecret { get; init; }

    /// <summary>Whether the made-up card is approved or declined; null only asks where the payment is.</summary>
    public bool? Approve { get; init; }
}

/// <summary>Where a test payment is.</summary>
/// <param name="State"><c>succeeded</c>, <c>pending</c> after a decline, <c>cancelled</c>, or <c>unused</c> when the order no longer needed it and the money goes back.</param>
public sealed record TestPaymentResponse(PaymentState State);
