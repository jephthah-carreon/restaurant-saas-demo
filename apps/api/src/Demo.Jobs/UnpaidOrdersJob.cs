using Demo.Data;
using Demo.Data.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Expires every tenant's orders that nobody paid for in time (D9.4 (8)), which gives back what they held. The payment is
/// stopped at the provider first. One that went through wins, and its order is marked paid here, since the provider's own
/// message may never come. One still under way keeps its order; each run asks again.
/// </summary>
public sealed partial class UnpaidOrdersJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, IPaymentGateway gateway, TimeProvider timeProvider, ILogger<UnpaidOrdersJob> logger) : IJob
{
    public static readonly TimeSpan TimeToPay = TimeSpan.FromMinutes(30);

    /// <summary>An order for a later time ends at that time, but not before its customer had this long to pay.</summary>
    public static readonly TimeSpan LeastTimeToPay = TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is not AuditContext actor)
        {
            throw new InvalidOperationException("The job's scope doesn't say who acts.");
        }

        var expired = 0;
        var due = await Due(db.Orders.IgnoreTenantFilter())
            .OrderBy(order => order.PlacedAtUtc)
            .Select(order => new { order.Id, order.TenantId })
            .ToListAsync(cancellationToken);
        var failures = new ItemFailures("Expiring unpaid orders");
        foreach (var order in due)
        {
            try
            {
                expired += await ExpireAsync(order.Id, order.TenantId, actor, cancellationToken) ? 1 : 0;
            }
            catch (Exception exception) when (exception.IsLostRace())
            {
                // Paid, cancelled or replaced at this very moment. If it still waits, the next run sees it.
            }
            catch (PaymentProviderException exception)
            {
                LogNotStopped(logger, order.Id, exception.Reason, exception.Message);
                failures.Add(exception);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, order.Id);
                failures.Add(exception);
            }
        }

        LogExpired(logger, expired);
        failures.ThrowIfAny();
    }

    /// <summary>Unpaid for too long, and no money came in for it.</summary>
    private IQueryable<Order> Due(IQueryable<Order> orders)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var (placedBy, latest) = (now - TimeToPay, now - LeastTimeToPay);
        return orders.Where(order => order.Status == OrderStatus.AwaitingPayment
            && (order.PlacedAtUtc <= placedBy || (order.PickupAtUtc <= now && order.PlacedAtUtc <= latest))
            && !order.Payments.Any(payment => payment.Status == PaymentState.Succeeded || payment.Status == PaymentState.Mismatched));
    }

    private async Task<bool> ExpireAsync(Guid id, Guid tenantId, AuditContext actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
        var tenantDb = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var order = await Due(tenantDb.Orders.AsTracking().Include(row => row.Payments).Include(row => row.Refunds).AsSplitQuery())
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (order is null)
        {
            return false;
        }

        var account = await tenantDb.PaymentAccountOfAsync(tenantId, cancellationToken);
        if (await gateway.StopAsync(account, order.Payments, cancellationToken) is { } kept)
        {
            if (kept is { State: PaymentState.Succeeded, Received: { } received })
            {
                LogPaidUnheard(logger, id);
                await scope.ServiceProvider.GetRequiredService<PaymentSettling>().SucceedAsync(
                    order,
                    order.Payments.Single(payment => payment.ProviderPaymentId == kept.ProviderPaymentId),
                    received.Minor,
                    received.Currency,
                    timeProvider.GetUtcNow().UtcDateTime,
                    cancellationToken);
                // Also when only the payment changed: the order shows it, so it gets a new version with it.
                tenantDb.Entry(order).Property(row => row.UpdatedAtUtc).IsModified = true;
                await tenantDb.SaveChangesAsync(cancellationToken);
            }
            else
            {
                LogUnderWay(logger, id, kept.State);
            }

            return false;
        }

        order.ExpireUnpaid(timeProvider.GetUtcNow().UtcDateTime);
        await tenantDb.SaveChangesAsync(cancellationToken);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Expired {Count} unpaid orders")]
    private static partial void LogExpired(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} ran out of time, but its payment is {State}, so it stays")]
    private static partial void LogUnderWay(ILogger logger, Guid orderId, PaymentState state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} was paid and the provider's message about it hasn't come, so its payment is settled now. If this repeats, check the webhook")]
    private static partial void LogPaidUnheard(ILogger logger, Guid orderId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Order {OrderId} couldn't be expired, so it stays until the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid orderId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The payment of order {OrderId} couldn't be stopped ({Reason}), so the order stays until the next run: {Detail}")]
    private static partial void LogNotStopped(ILogger logger, Guid orderId, PaymentFailure reason, string detail);
}
