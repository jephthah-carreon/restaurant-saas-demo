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
/// stopped at the provider first. One that went through just before wins: its order stays until the provider's own message
/// marks it paid. One still under way keeps its order; each run asks again.
/// </summary>
public sealed partial class UnpaidOrdersJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, IPaymentGateway gateway, TimeProvider timeProvider, ILogger<UnpaidOrdersJob> logger) : IJob
{
    public static readonly TimeSpan TimeToPay = TimeSpan.FromMinutes(30);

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
        foreach (var order in due)
        {
            try
            {
                expired += await ExpireAsync(order.Id, order.TenantId, actor, cancellationToken) ? 1 : 0;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Paid, cancelled or replaced at this very moment. If it still waits, the next run sees it.
            }
            catch (PaymentProviderException exception)
            {
                LogNotStopped(logger, order.Id, exception.Reason, exception.Message);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, order.Id);
            }
        }

        LogExpired(logger, expired);
    }

    /// <summary>Unpaid for too long, and no money came in for it.</summary>
    private IQueryable<Order> Due(IQueryable<Order> orders)
    {
        var placedBy = timeProvider.GetUtcNow().UtcDateTime - TimeToPay;
        return orders.Where(order => order.Status == OrderStatus.AwaitingPayment
            && order.PlacedAtUtc <= placedBy
            && !order.Payments.Any(payment => payment.Status == PaymentState.Succeeded || payment.Status == PaymentState.Mismatched));
    }

    private async Task<bool> ExpireAsync(Guid id, Guid tenantId, AuditContext actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
        var tenantDb = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var order = await Due(tenantDb.Orders.AsTracking().Include(row => row.Payments))
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (order is null)
        {
            return false;
        }

        var account = await tenantDb.PaymentAccountOfAsync(tenantId, cancellationToken);
        foreach (var payment in order.Payments)
        {
            if (payment.ProviderPaymentId is not { } providerId || payment.Status == PaymentState.Unused)
            {
                continue;
            }

            if (payment.Provider != gateway.Provider)
            {
                // Only its own provider can stop it. The test provider's payments never hold money.
                if (payment.Provider == PaymentProviders.Test)
                {
                    continue;
                }

                LogOtherProvider(logger, id, payment.Provider);
                return false;
            }

            var state = (await gateway.CancelAsync(account, providerId, cancellationToken)).State;
            if (state != PaymentState.Cancelled)
            {
                // Not saved: the provider's own messages do that, and a later one may have come already.
                LogStillPaid(logger, id, state);
                return false;
            }
        }

        order.ExpireUnpaid(timeProvider.GetUtcNow().UtcDateTime);
        await tenantDb.SaveChangesAsync(cancellationToken);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Expired {Count} unpaid orders")]
    private static partial void LogExpired(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} ran out of time, but its payment is {State}, so it stays")]
    private static partial void LogStillPaid(ILogger logger, Guid orderId, PaymentState state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} ran out of time, but {Provider}, which isn't in use now, has its payment, so it stays")]
    private static partial void LogOtherProvider(ILogger logger, Guid orderId, string provider);

    [LoggerMessage(Level = LogLevel.Error, Message = "Order {OrderId} couldn't be expired, so it stays until the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid orderId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The payment of order {OrderId} couldn't be stopped ({Reason}), so the order stays until the next run: {Detail}")]
    private static partial void LogNotStopped(ILogger logger, Guid orderId, PaymentFailure reason, string detail);
}
