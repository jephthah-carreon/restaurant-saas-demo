using Demo.Data;
using Demo.Data.Customers;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Empties the customers' details on orders older than their restaurant keeps them (D9.5 (5)), and the customers who have
/// no order with details left. It goes in small batches, so a long backlog holds nothing up; what fails is still there
/// for the next run.
/// </summary>
public sealed partial class CustomerDetailsJob(
    DemoDbContext db, IServiceScopeFactory scopes, AuditContextHolder audit, TimeProvider timeProvider, ILogger<CustomerDetailsJob> logger) : IJob
{
    public const int BatchSize = 200;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (audit.Current is not AuditContext actor)
        {
            throw new InvalidOperationException("The job's scope doesn't say who acts.");
        }

        var tenants = await db.TenantSettings.IgnoreTenantFilter()
            .Where(settings => settings.KeepOrderDetailsDays != null)
            .Select(settings => settings.TenantId)
            .ToListAsync(cancellationToken);
        var failures = new ItemFailures("Emptying old customer details");
        foreach (var tenantId in tenants)
        {
            try
            {
                var orders = await AllAsync(tenantId, actor, (erasing, until, token) => erasing.EraseOrdersAsync(until, BatchSize, token), cancellationToken);
                var customers = await AllAsync(tenantId, actor, (erasing, until, token) => erasing.EraseCustomersAsync(until, BatchSize, token), cancellationToken);
                if (orders + customers > 0)
                {
                    LogEmptied(logger, orders, customers, tenantId);
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, tenantId);
                failures.Add(exception);
            }
        }

        failures.ThrowIfAny();
    }

    /// <summary>Goes batch by batch, each by the setting as it is then: what is emptied can't come back, so turning it off counts at once.</summary>
    private async Task<int> AllAsync(
        Guid tenantId, AuditContext actor, Func<CustomerErasing, DateTime, CancellationToken, Task<int>> batch, CancellationToken cancellationToken)
    {
        var all = 0;
        while (true)
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
            scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(actor);
            if (await scope.ServiceProvider.GetRequiredService<DemoDbContext>().TenantSettings
                .Select(settings => settings.KeepOrderDetailsDays).SingleOrDefaultAsync(cancellationToken) is not { } days)
            {
                return all;
            }

            var until = timeProvider.GetUtcNow().UtcDateTime.AddDays(-days);
            var count = await batch(scope.ServiceProvider.GetRequiredService<CustomerErasing>(), until, cancellationToken);
            all += count;
            if (count < BatchSize)
            {
                return all;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Emptied the customer's details on {Orders} old orders and {Customers} customers of restaurant {TenantId}")]
    private static partial void LogEmptied(ILogger logger, int orders, int customers, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The old customer details of restaurant {TenantId} couldn't all be emptied, so the rest stay until the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid tenantId);
}
