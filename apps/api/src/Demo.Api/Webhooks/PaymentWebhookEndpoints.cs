using System.Text;
using Demo.Api.Access;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Features.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Webhooks;

/// <summary>
/// What payment providers call (D5.6): one address per provider and market, such as <c>/api/webhooks/stripe/us</c>. Any
/// answer but a 2xx makes the provider send the event again later, for days.
/// </summary>
internal sealed partial class PaymentWebhookEndpoints
{
    private const int MaxBodyBytes = 256 * 1024;

    /// <summary>How often to try when other events or requests change the same order at the same moment.</summary>
    private const int Tries = 5;

    /// <summary>SQL Server's error for the one it stopped of two that waited for each other.</summary>
    private const int Deadlock = 1205;

    public static void Map(RouteGroupBuilder webhooks) =>
        webhooks.MapPost("/{provider}/{market}", ReceiveAsync)
            .AllowAnonymousAccess()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));

    private static async Task<Results<Ok, NotFound, BadRequest, StatusCodeHttpResult>> ReceiveAsync(
        string provider,
        string market,
        HttpRequest request,
        IEnumerable<IPaymentWebhooks> readers,
        DemoDbContext db,
        IServiceScopeFactory scopes,
        ILogger<PaymentWebhookEndpoints> logger,
        CancellationToken cancellationToken)
    {
        if (readers.FirstOrDefault(reader => reader.Provider == provider) is not { } webhooks
            || Enum.GetValues<Market>().Where(known => known.ToString().Equals(market, StringComparison.OrdinalIgnoreCase)).ToList() is not [var place]
            || await db.PaymentAccounts.AsNoTracking().SingleOrDefaultAsync(row => row.Market == place, cancellationToken) is not { } account)
        {
            return TypedResults.NotFound();
        }

        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        var payload = buffer.ToArray();
        PaymentEvent? happened;
        try
        {
            happened = webhooks.Read(account, Encoding.UTF8.GetString(payload), request.Headers[webhooks.SignatureHeader]);
        }
        catch (PaymentProviderException exception) when (exception.Reason == PaymentFailure.Refused)
        {
            LogRefused(logger, provider, place, exception.Message);
            return TypedResults.BadRequest();
        }
        catch (PaymentProviderException exception)
        {
            LogNotSetUp(logger, provider, place, exception.Message);
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (happened is null)
        {
            return TypedResults.Ok();
        }

        if (await OwnerAsync(scopes, provider, happened, cancellationToken) is not { } owner)
        {
            // Another environment that shares the test account. A payment of ours has its row before anyone can pay it.
            LogUnknown(logger, happened.GetType().Name, happened.Id);
            return TypedResults.Ok();
        }

        if (happened.TenantId != owner.TenantId || happened.OrderId != owner.OrderId)
        {
            LogDisagrees(logger, happened.Id, owner.TenantId, owner.OrderId, happened.TenantId, happened.OrderId);
            return TypedResults.BadRequest();
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<TenantContext>().Use(owner.TenantId);
                scope.ServiceProvider.GetRequiredService<AuditContextHolder>()
                    .Use(AuditContext.System(provider, request.HttpContext.TraceIdentifier));
                await scope.ServiceProvider.GetRequiredService<PaymentEvents>()
                    .HandleAsync($"{provider}-{place.ToString().ToLowerInvariant()}", provider, happened, payload, cancellationToken);
                return TypedResults.Ok();
            }
            catch (Exception exception) when (attempt < Tries && IsConflict(exception))
            {
                // Read it again as it is now.
            }
        }
    }

    /// <summary>The payment's restaurant, looked up on the login that reads across tenants, in a scope that does nothing else.</summary>
    private static async Task<PaymentOwner?> OwnerAsync(
        IServiceScopeFactory scopes, string provider, PaymentEvent happened, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();
        return await PaymentEvents.OwnerAsync(
            scope.ServiceProvider.GetRequiredService<DemoDbContext>(), provider, happened.ProviderPaymentId, cancellationToken);
    }

    private static bool IsConflict(Exception exception) =>
        exception is DbUpdateConcurrencyException || (exception as SqlException ?? exception.InnerException as SqlException)?.Number == Deadlock;

    [LoggerMessage(LogLevel.Warning, "Refused a {Provider} {Market} webhook: {Reason}")]
    private static partial void LogRefused(ILogger logger, string provider, Market market, string reason);

    [LoggerMessage(LogLevel.Error, "A {Provider} {Market} webhook can't be read: {Reason}")]
    private static partial void LogNotSetUp(ILogger logger, string provider, Market market, string reason);

    [LoggerMessage(LogLevel.Warning, "{Event} {EventId} is for a payment that isn't ours")]
    private static partial void LogUnknown(ILogger logger, string @event, string eventId);

    [LoggerMessage(LogLevel.Error, "Refused event {EventId}: its payment belongs to order {OrderId} of {TenantId}, and it names order {NamedOrderId} of {NamedTenantId}")]
    private static partial void LogDisagrees(ILogger logger, string eventId, Guid tenantId, Guid orderId, Guid? namedTenantId, Guid? namedOrderId);
}
