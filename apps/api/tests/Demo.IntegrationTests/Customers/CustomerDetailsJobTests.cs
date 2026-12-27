using Demo.Data;
using Demo.Data.Customers;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Customers;

/// <summary>Emptying customers' details once their orders are older than the restaurant keeps them (D9.5 (5)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CustomerDetailsJobTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly _old = _today.AddDays(-41);
    private static readonly DateOnly _recent = _today.AddDays(-39);

    private SalesPlace _place = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "keeping", TaxPresets.Austin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Old_finished_orders_lose_their_details_and_customers_only_when_all_their_orders_did()
    {
        await KeepAsync(_place, 40);
        var gone = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await SellAsync(gone, _old, OrderStatus.Delivered);
        await SellAsync(gone, _old, OrderStatus.Expired);
        var back = await CustomerRows.AddCustomerAsync(sql, _place, _recent);
        var backOld = await SellAsync(back, _old, OrderStatus.Delivered);
        var backRecent = await SellAsync(back, _recent, OrderStatus.Delivered);

        await RunAsync();

        (await CustomerRows.PersonalAsync(sql, _place, gone)).ShouldAllBe(row => row.Value == null);
        (await ErasedOrdersAsync(back)).ShouldBe([backOld]);
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            var customers = await db.Customers.ToDictionaryAsync(row => row.Id, Ct);
            customers[gone].ErasedAtUtc.ShouldNotBeNull();
            customers[back].Name.ShouldBe(CustomerRows.Person);
            (await db.OutgoingEmails.Where(email => email.OrderId != null).Select(email => email.OrderId).ToListAsync(Ct)).ShouldBe([backRecent]);
            var entries = await db.AuditLog.Where(row => row.Action.EndsWith("details_expired")).ToListAsync(Ct);
            entries.Select(entry => entry.Action).ShouldBe(["order.details_expired", "customer.details_expired"], ignoreOrder: true);
            entries.ShouldAllBe(entry => !entry.Changes!.Contains(CustomerRows.Person));
            return true;
        });
    }

    [Fact]
    public async Task An_order_that_isnt_finished_keeps_its_details_and_its_customers()
    {
        await KeepAsync(_place, 40);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await SellAsync(customer, _old, OrderStatus.OutForDelivery);
        var before = await CustomerRows.PersonalAsync(sql, _place, customer);

        await RunAsync();

        (await CustomerRows.PersonalAsync(sql, _place, customer)).ShouldBe(before);
    }

    [Fact]
    public async Task Nothing_goes_while_the_setting_is_off()
    {
        await KeepAsync(_place, null);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await SellAsync(customer, _old, OrderStatus.Delivered);

        await RunAsync();

        (await ErasedOrdersAsync(customer)).ShouldBeEmpty();
    }

    [Fact]
    public async Task More_than_one_batch_goes_in_one_run()
    {
        await KeepAsync(_place, 40);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await SellAsync(customer, _old, OrderStatus.Delivered);
        await CopyAsync("Order");

        await RunAsync();

        (await ErasedOrdersAsync(customer)).Count.ShouldBe(CustomerDetailsJob.BatchSize + 1);
    }

    [Fact]
    public async Task More_than_one_batch_of_customers_goes_in_one_run()
    {
        await KeepAsync(_place, 40);
        await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await CopyAsync("Customer");

        await RunAsync();

        (await SalesRows.InTenantAsync(sql, _place.TenantId, db => db.Customers.CountAsync(row => row.ErasedAtUtc != null, Ct))).ShouldBe(CustomerDetailsJob.BatchSize + 1);
    }

    [Fact]
    public async Task Turning_it_off_stops_a_run_at_its_next_batch()
    {
        await KeepAsync(_place, 40);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        await SellAsync(customer, _old, OrderStatus.Delivered);
        await CopyAsync("Order");
        await ExecuteAsync("CREATE TRIGGER app.TR_Test_TurnOff ON app.[Order] AFTER UPDATE AS UPDATE app.TenantSettings SET KeepOrderDetailsDays = NULL;");
        try
        {
            await RunAsync();
        }
        finally
        {
            await ExecuteAsync("DROP TRIGGER app.TR_Test_TurnOff;");
        }

        (await ErasedOrdersAsync(customer)).Count.ShouldBe(CustomerDetailsJob.BatchSize);
    }

    [Fact]
    public async Task A_customer_who_orders_during_the_run_keeps_their_details()
    {
        await KeepAsync(_place, 40);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, _old);
        Task run = Task.CompletedTask;
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            // As the checkout does it: under the customer's lock.
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            await db.LockUntilCommitAsync(CustomerErasing.LockName(customer), Ct);
            run = RunAsync();
            while (!await IsWaitingForLockAsync())
            {
                run.IsCompleted.ShouldBeFalse("The run didn't wait for the customer's lock.");
                await Task.Delay(50, Ct);
            }

            await db.Customers.ExecuteUpdateAsync(set => set.SetProperty(row => row.LastOrderAtUtc, DateTime.UtcNow), Ct);
            await transaction.CommitAsync(Ct);
            return true;
        });
        await run;

        (await SalesRows.InTenantAsync(sql, _place.TenantId, db => db.Customers.Select(row => row.Name).SingleAsync(Ct))).ShouldBe(CustomerRows.Person);
    }

    /// <summary>Adds as many copies of the one row there is as go in a batch, so a run needs a second one.</summary>
    private async Task CopyAsync(string table)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var copy = connection.CreateCommand();
        copy.CommandText = """
            EXEC sp_set_session_context N'TenantId', @tenant;
            DECLARE @columns nvarchar(max), @values nvarchar(max);
            SELECT @columns = STRING_AGG(CAST(QUOTENAME(name) AS nvarchar(max)), ','),
                @values = STRING_AGG(CAST(CASE name WHEN 'Id' THEN 'NEWID()' WHEN 'Number' THEN 'Number + n.value'
                    WHEN 'TrackingTokenHash' THEN 'NULL' WHEN 'EmailTokenHash' THEN 'NULL' WHEN 'CheckoutKey' THEN 'NULL' WHEN 'EmailHash' THEN 'NULL'
                    ELSE QUOTENAME(name) END AS nvarchar(max)), ',')
            FROM sys.columns WHERE object_id = OBJECT_ID(@table) AND is_computed = 0 AND system_type_id <> 189;
            DECLARE @sql nvarchar(max) = N'INSERT ' + @table + N' (' + @columns + N') SELECT ' + @values + N' FROM ' + @table + N' CROSS JOIN GENERATE_SERIES(1, @count) AS n';
            EXEC sp_executesql @sql, N'@count int', @count = @count;
            """;
        copy.Parameters.AddWithValue("@tenant", _place.TenantId);
        copy.Parameters.AddWithValue("@table", $"app.[{table}]");
        copy.Parameters.AddWithValue("@count", CustomerDetailsJob.BatchSize);
        await copy.ExecuteNonQueryAsync(Ct);
    }

    private async Task<bool> IsWaitingForLockAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND request_status = 'WAIT';", connection);
        return (int)(await command.ExecuteScalarAsync(Ct))! > 0;
    }

    [Fact]
    public async Task What_fails_holds_no_other_restaurant_up_and_goes_at_the_next_run()
    {
        var other = await SalesRows.AddPlaceAsync(sql, "keeping-too", TaxPresets.Austin);
        await KeepAsync(_place, 40);
        await KeepAsync(other, 40);
        var customers = new List<(SalesPlace Place, Guid Id)>();
        foreach (var place in new[] { _place, other })
        {
            var id = await CustomerRows.AddCustomerAsync(sql, place, _old);
            await CustomerRows.SellAsync(sql, place, _old, id, 0, OrderStatus.Delivered);
            customers.Add((place, id));
        }

        await ExecuteAsync($"CREATE TRIGGER app.TR_Test_Refuse ON app.[Order] AFTER UPDATE AS IF EXISTS (SELECT 1 FROM inserted WHERE TenantId = '{_place.TenantId}') THROW 50000, 'Refused for a test.', 1;");
        try
        {
            await Should.ThrowAsync<InvalidOperationException>(() => RunAsync());
        }
        finally
        {
            await ExecuteAsync("DROP TRIGGER app.TR_Test_Refuse;");
        }

        (await CustomerRows.PersonalAsync(sql, _place, customers[0].Id)).ShouldAllBe(row => row.Value != null);
        (await CustomerRows.PersonalAsync(sql, other, customers[1].Id)).ShouldAllBe(row => row.Value == null);

        await RunAsync();

        (await CustomerRows.PersonalAsync(sql, _place, customers[0].Id)).ShouldAllBe(row => row.Value == null);
    }

    private Task<Guid> SellAsync(Guid customer, DateOnly day, OrderStatus status) => CustomerRows.SellAsync(sql, _place, day, customer, 0, status);

    private Task<int> KeepAsync(SalesPlace place, int? days) => SalesRows.InTenantAsync(sql, place.TenantId, db =>
    {
        db.TenantSettings.Add(new() { KeepOrderDetailsDays = days });
        return db.SaveChangesAsync(Ct);
    });

    private Task<List<Guid>> ErasedOrdersAsync(Guid customer) => SalesRows.InTenantAsync(sql, _place.TenantId, db =>
        db.Orders.Where(order => order.CustomerId == customer && order.DetailsErasedAtUtc != null).Select(order => order.Id).ToListAsync(Ct));

    private async Task ExecuteAsync(string text)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new SqlCommand(text, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task RunAsync()
    {
        await using var services = sql.CreateServices(
            TimeProvider.System,
            added =>
            {
                added.AddLogging();
                added.AddScoped<AuditContextHolder>();
                added.AddScoped<CustomerDetailsJob>();
            },
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System($"job:{nameof(CustomerDetailsJob)}"));
        await scope.ServiceProvider.GetRequiredService<CustomerDetailsJob>().RunAsync(Ct);
    }
}
