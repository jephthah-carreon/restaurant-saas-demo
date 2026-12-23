using System.Collections.Concurrent;
using Demo.Data;
using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.IntegrationTests.Ordering;

/// <summary>Orders in the database: what is kept, what is refused, and whose details stay out of the logs (D9.4, D9.5).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class OrderTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateTime _noon = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc);
    private static readonly string[] _personal =
        ["Casey Probe", "casey.probe@example.test", "5550100", "1 Probe Street", "Probeville", "PX", "78799", "Ring the probe bell", "Dana Courier", "5550199", "Casey was upset"];

    private readonly LogLines _log = new();
    private Guid _tenant;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "orders");
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        await TenantRows.AddStoreAsync(sql, _tenant, "chicago");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await InTenantAsync(async db =>
        {
            var store = await StoreAsync(db);
            db.TaxProfiles.Add(TaxPresets.Austin.ProfileFor(store.Id));
            db.TaxComponents.AddRange(TaxPresets.Austin.ComponentsFor(store.Id));
            var food = await db.TaxCategories.SingleAsync(category => category.Kind == TaxCategoryKind.PreparedFood, Ct);
            db.MenuItems.Add(new() { Name = "Burger", BasePrice = 15.50m, TaxCategoryId = food.Id });
            var side = db.ModifierGroups.Add(new() { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new() { ModifierGroupId = side.Id, Name = "Onion rings", PriceDelta = 1.50m });
            return await db.SaveChangesAsync(Ct);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_order_is_kept_with_everything_that_belongs_to_it()
    {
        var id = await PlaceAsync(withPayment: true);

        var order = await InTenantAsync(db => FullOrders(db).SingleAsync(row => row.Id == id, Ct));
        order.TenantId.ShouldBe(_tenant);
        (order.Number, order.BusinessDate, order.LocalHour).ShouldBe((1, new DateOnly(2026, 12, 23), 13));
        var line = order.Lines.Single(row => row.Kind == OrderLineKind.Item);
        (line.Name, line.Quantity, line.TotalMinor).ShouldBe(("Burger", 2, 3400));
        line.Options.ShouldHaveSingleItem().Name.ShouldBe("Onion rings");
        var share = line.Taxes.ShouldHaveSingleItem();
        (share.OrderTax.Code, share.TaxMinor).ShouldBe(("TX_SALES", 281));
        order.Taxes.ShouldHaveSingleItem().TaxMinor.ShouldBe(322);
        order.History.ShouldHaveSingleItem().To.ShouldBe(OrderStatus.AwaitingPayment);
        order.Payments.ShouldHaveSingleItem().ProviderPaymentId.ShouldBe("pay_1");
        order.Refunds.ShouldHaveSingleItem().Lines.ShouldHaveSingleItem().Quantity.ShouldBe(1);
        order.DeliveryJobs.ShouldHaveSingleItem().Provider.ShouldBe(DeliveryProvider.Manual);
    }

    [Fact]
    public async Task An_order_stands_in_the_audit_log_once_and_without_its_customer()
    {
        await PlaceAsync(withPayment: true);

        await using var connection = await OpenAsync();
        var entries = new List<(string Action, string Changes)>();
        await using var command = new SqlCommand("SELECT [Action], ISNULL([Changes], N'') FROM [audit].[AuditLog] WHERE [TenantId] = @tenant", connection);
        command.Parameters.AddWithValue("@tenant", _tenant);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            entries.Add((reader.GetString(0), reader.GetString(1)));
        }

        entries.Count(entry => entry.Action == "order.created").ShouldBe(1);
        entries.Select(entry => entry.Action).ShouldNotContain(action => action.StartsWith("orderLine", StringComparison.Ordinal)
            || action.StartsWith("orderTax", StringComparison.Ordinal) || action.StartsWith("orderStatusChange", StringComparison.Ordinal));
        entries.Select(entry => entry.Action).ShouldContain("refund.created");
        foreach (var value in _personal)
        {
            entries.ShouldAllBe(entry => !entry.Changes.Contains(value, StringComparison.OrdinalIgnoreCase));
        }

        entries.ShouldAllBe(entry => !entry.Changes.Contains(Convert.ToBase64String(Customer.HashOf("casey.probe@example.test")), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Changing_a_line_that_is_written_once_is_still_audited()
    {
        var id = await PlaceAsync();

        await InTenantAsync(async db =>
        {
            var order = await FullOrders(db).AsTracking().SingleAsync(row => row.Id == id, Ct);
            db.Entry(order.Lines[0]).Property(line => line.Name).CurrentValue = "Tampered";
            return await db.SaveChangesAsync(Ct);
        });

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [audit].[AuditLog] WHERE [Action] = 'orderLine.updated'", connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_line_added_alone_is_audited()
    {
        var id = await PlaceAsync();

        await InTenantAsync(db =>
        {
            db.Add(new OrderLine { OrderId = id, Kind = OrderLineKind.Surcharge, Name = "Later", Quantity = 1, UnitPriceMinor = 0, TotalMinor = 0, SortOrder = 9 });
            return db.SaveChangesAsync(Ct);
        });

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [audit].[AuditLog] WHERE [Action] = 'orderLine.created'", connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe(1);
    }

    [Theory]
    [InlineData("[app].[Refund] SET [PaymentId] = (SELECT TOP 1 p.[Id] FROM [app].[Payment] AS p WHERE p.[OrderId] <> [app].[Refund].[OrderId])", "FK_Refund_Payment")]
    [InlineData("[app].[RefundLine] SET [OrderLineId] = (SELECT TOP 1 l.[Id] FROM [app].[OrderLine] AS l WHERE l.[OrderId] <> [app].[RefundLine].[OrderId])", "FK_RefundLine_OrderLine")]
    [InlineData("[app].[OrderLineTax] SET [OrderTaxId] = (SELECT TOP 1 t.[Id] FROM [app].[OrderTax] AS t WHERE t.[OrderId] <> [app].[OrderLineTax].[OrderId])", "FK_OrderLineTax_OrderTax")]
    public async Task Parts_of_one_order_never_point_at_another(string change, string link)
    {
        await PlaceAsync(withPayment: true);
        await PlaceAsync(withPayment: true, email: "other@example.test", paymentId: "pay_2");

        (await RefusalAsync($"UPDATE {change}")).ShouldContain(link);
    }

    [Fact]
    public async Task Customers_details_never_reach_the_logs_even_when_a_save_fails()
    {
        await PlaceAsync(withPayment: true);

        // The same email again breaks the unique index, and SQL Server names the value that broke it.
        await Should.ThrowAsync<DbUpdateException>(() => InTenantAsync(db =>
        {
            db.Customers.Add(NewCustomer("Casey.Probe@Example.test "));
            return db.SaveChangesAsync(Ct);
        }));

        _log.Lines.ShouldContain(line => line.Contains("IX_Customer_TenantId_EmailHash", StringComparison.Ordinal));
        foreach (var value in _personal)
        {
            _log.Lines.ShouldAllBe(line => !line.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task A_customers_details_can_be_emptied_and_the_order_stays_whole()
    {
        var id = await PlaceAsync(withPayment: true);
        var before = await ReceiptAsync(id);
        (await FindAnywhereAsync("casey.probe@example.test")).ShouldBe(["app.Customer.Email", "app.Order.CustomerEmail"], ignoreOrder: true);

        await InTenantAsync(async db =>
        {
            var order = await FullOrders(db).AsTracking().SingleAsync(row => row.Id == id, Ct);
            var customer = await db.Customers.AsTracking().SingleAsync(row => row.Id == order.CustomerId, Ct);
            foreach (var entry in db.ChangeTracker.Entries())
            {
                foreach (var property in entry.Properties.Where(property =>
                    property.Metadata.PropertyInfo?.IsDefined(typeof(Microsoft.AspNetCore.Identity.PersonalDataAttribute), inherit: false) == true))
                {
                    property.CurrentValue = null;
                }
            }

            order.DetailsErasedAtUtc = _noon;
            customer.ErasedAtUtc = _noon;
            return await db.SaveChangesAsync(Ct);
        });

        (await ReceiptAsync(id)).ShouldBe(before);
        foreach (var value in _personal.Where(value => value.Length > 2))
        {
            (await FindAnywhereAsync(value)).ShouldBeEmpty(value);
        }
    }

    [Theory]
    [InlineData("[TotalMinor] = [TotalMinor] + 1", "CK_Order_Total")]
    [InlineData("[TaxMinor] = [TaxMinor] + 1", "CK_Order_Total")]
    [InlineData("[TipMinor] = -1, [TotalMinor] = [TotalMinor] - 1", "CK_Order_Amounts")]
    [InlineData("[DiscountMinor] = [SubtotalMinor] + [ChargesMinor] + 1, [TotalMinor] = [TaxMinor] + [TipMinor] - 1", "CK_Order_DiscountMinor")]
    [InlineData("[RefundedMinor] = [TotalMinor] + 1", "CK_Order_RefundedMinor")]
    [InlineData("[AddressLine1] = NULL", "CK_Order_Address")]
    [InlineData("[TableNumber] = N'4'", "CK_Order_TableNumber")]
    [InlineData("[PickupAtUtc] = [PlacedAtUtc]", "CK_Order_PickupAtUtc")]
    [InlineData("[ExternalId] = 'x'", "CK_Order_External")]
    [InlineData("[LocalHour] = 24", "CK_Order_LocalHour")]
    public async Task The_database_refuses_an_order_that_doesnt_add_up(string change, string constraint)
    {
        await PlaceAsync();

        (await RefusalAsync($"UPDATE [app].[Order] SET {change}")).ShouldContain(constraint);
    }

    [Theory]
    [InlineData("[app].[OrderLine] SET [TotalMinor] = [TotalMinor] + 1", "CK_OrderLine_TotalMinor")]
    [InlineData("[app].[OrderLine] SET [DiscountMinor] = [TotalMinor] + 1", "CK_OrderLine_DiscountMinor")]
    [InlineData("[app].[OrderLine] SET [Kind] = 'ComboPart'", "CK_OrderLine_ParentLineId")]
    [InlineData("[app].[OrderLine] SET [MenuItemId] = NULL WHERE [Kind] = 'Item'", "CK_OrderLine_MenuItemId")]
    [InlineData("[app].[DeliveryJob] SET [QuotedFeeMinor] = -1", "CK_DeliveryJob_Fees")]
    [InlineData("[app].[OrderDiscount] SET [Code] = NULL", "CK_OrderDiscount_Kind")]
    [InlineData("[app].[OrderDiscount] SET [Kind] = 'Comp', [Reason] = N'Late'", "CK_OrderDiscount_Kind")]
    [InlineData("[app].[Refund] SET [TaxMinor] = [AmountMinor] + 1", "CK_Refund_Amounts")]
    [InlineData("[app].[RefundLine] SET [Quantity] = 0", "CK_RefundLine_Quantity")]
    public async Task The_database_refuses_parts_that_dont_add_up(string change, string constraint)
    {
        await PlaceAsync(withPayment: true);

        (await RefusalAsync($"UPDATE {change}")).ShouldContain(constraint);
    }

    [Fact]
    public async Task Orders_placed_at_once_get_numbers_in_a_row()
    {
        const int Together = 20;

        await Task.WhenAll(Enumerable.Range(0, Together).Select(_ => PlaceAsync()));

        var numbers = await InTenantAsync(db => db.Orders.Select(order => order.Number).OrderBy(number => number).ToListAsync(Ct));
        numbers.ShouldBe(Enumerable.Range(1, Together));
    }

    [Fact]
    public async Task Each_store_and_trading_day_counts_from_one()
    {
        await PlaceAsync();
        await PlaceAsync();
        var otherStore = await PlaceAsync(slug: "chicago");
        var afterMidnight = await PlaceAsync(at: _noon.AddHours(14)); // 03:00, before the closeout
        var nextDay = await PlaceAsync(at: _noon.AddHours(24));

        var numbers = await InTenantAsync(db => db.Orders.ToDictionaryAsync(order => order.Id, order => (order.Number, order.BusinessDate.Day), Ct));
        numbers[otherStore].ShouldBe((1, 23));
        numbers[afterMidnight].ShouldBe((3, 23));
        numbers[nextDay].ShouldBe((1, 24));
    }

    [Fact]
    public async Task One_payment_at_the_provider_belongs_to_one_order()
    {
        await PlaceAsync(withPayment: true);

        var refusal = await Should.ThrowAsync<DbUpdateException>(() => PlaceAsync(withPayment: true, email: "other@example.test"));

        refusal.InnerException!.Message.ShouldContain("IX_Payment_Provider_ProviderPaymentId");
    }

    private static Customer NewCustomer(string email) => new()
    {
        Name = "Casey Probe",
        Email = email,
        EmailHash = Customer.HashOf(email),
        Phone = "5550100",
        FirstOrderAtUtc = _noon,
        LastOrderAtUtc = _noon,
    };

    private static IQueryable<Order> FullOrders(DemoDbContext db) => db.Orders.AsSplitQuery()
        .Include(order => order.Lines).ThenInclude(line => line.Options)
        .Include(order => order.Lines).ThenInclude(line => line.Taxes).ThenInclude(share => share.OrderTax)
        .Include(order => order.Taxes)
        .Include(order => order.History)
        .Include(order => order.Payments)
        .Include(order => order.Refunds).ThenInclude(refund => refund.Lines)
        .Include(order => order.DeliveryJobs);

    private static Task<Store> StoreAsync(DemoDbContext db, string slug = "austin") => db.Stores.SingleAsync(store => store.Slug == slug, Ct);

    /// <summary>Places an order for two burgers, delivered, the way checkout will.</summary>
    private Task<Guid> PlaceAsync(bool withPayment = false, string slug = "austin", DateTime? at = null, string? email = null, string paymentId = "pay_1") => InTenantAsync(async db =>
    {
        var utc = at ?? _noon;
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);
        var store = await StoreAsync(db, slug);
        var (terms, cart) = await TermsAsync(db, store, utc);
        var priced = await new OrderPricer(new TaxCalculator()).PriceAsync(terms, cart, Ct);
        var number = await db.NextOrderNumberAsync(store.Id, store.TradingDayAt(utc).BusinessDate, Ct);
        var order = OrderSnapshot.Of(store, terms, cart, priced, number, utc);
        (order.CustomerName, order.CustomerEmail, order.CustomerPhone) = ("Casey Probe", "casey.probe@example.test", "5550100");
        (order.AddressLine1, order.AddressCity, order.AddressRegion, order.AddressPostalCode) = ("1 Probe Street", "Probeville", "PX", "78799");
        order.Instructions = "Ring the probe bell";
        db.Orders.Add(order);
        if (withPayment)
        {
            var customer = NewCustomer(email ?? "casey.probe@example.test");
            db.Customers.Add(customer);
            order.CustomerId = customer.Id;
            var payment = new Payment { Provider = "test", ProviderPaymentId = paymentId, AmountMinor = order.TotalMinor };
            order.Payments.Add(payment);
            order.Discounts.Add(new() { Kind = OrderDiscountKind.PromoCode, Code = "NOTHING", AmountMinor = 0, CreatedAtUtc = utc });
            order.DeliveryJobs.Add(new() { CourierName = "Dana Courier", CourierPhone = "5550199" });
            db.ChangeTracker.DetectChanges();
            order.Refunds.Add(new()
            {
                PaymentId = payment.Id,
                AmountMinor = 1840,
                TaxMinor = 140,
                Reason = RefundReason.Quality,
                Note = "Casey was upset",
                BusinessDate = order.BusinessDate,
                Lines = [new() { OrderLineId = order.Lines[0].Id, Quantity = 1, AmountMinor = 1840, TaxMinor = 140 }],
            });
        }

        await db.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return order.Id;
    });

    private static async Task<(StoreTerms Terms, Cart Cart)> TermsAsync(DemoDbContext db, Store store, DateTime utc)
    {
        var food = await db.TaxCategories.SingleAsync(category => category.Kind == TaxCategoryKind.PreparedFood, Ct);
        var menu = await db.Menus.FirstAsync(Ct);
        var burger = await db.MenuItems.SingleAsync(item => item.Name == "Burger", Ct);
        var rings = await db.ModifierOptions.SingleAsync(option => option.Name == "Onion rings", Ct);
        var group = new ResolvedGroup(new ModifierGroup { Id = rings.ModifierGroupId, Name = "Side" }, 0, 1, [new(rings, new(1.50m, "USD"), false)]);
        var item = new ResolvedItem(burger, new(15.50m, "USD"), null, false, [group]);
        var terms = new StoreTerms(
            new ResolvedMenu(true, null, [new(new Category { Name = "Mains", MenuId = menu.Id }, [item])]),
            new StoreOrderingSettings { WebDelivery = true },
            new StorePaymentSettings { DeliveryFeeMinor = 499 },
            new Dictionary<Guid, TaxCategoryKind> { [food.Id] = food.Kind },
            TaxComponent.InForce(await db.TaxComponents.Where(row => row.StoreId == store.Id).ToListAsync(Ct), DateOnly.FromDateTime(utc)),
            PricesIncludeTax: false,
            "USD");
        return (terms, new Cart(OrderSource.Web, OrderType.Delivery, [new(burger.Id, 2, [rings.Id])], null));
    }

    private async Task<string> ReceiptAsync(Guid id)
    {
        var order = await InTenantAsync(db => FullOrders(db).SingleAsync(row => row.Id == id, Ct));
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            order.Number,
            order.BusinessDate,
            order.SubtotalMinor,
            order.ChargesMinor,
            order.TaxMinor,
            order.TotalMinor,
            Lines = order.Lines.OrderBy(line => line.SortOrder).Select(line => new { line.Name, line.Quantity, line.TotalMinor, Options = line.Options.Select(option => option.Name) }),
            Taxes = order.Taxes.Select(tax => new { tax.Name, tax.Rate, tax.TaxMinor }),
            Payments = order.Payments.Select(payment => new { payment.Provider, payment.AmountMinor }),
        });
    }

    /// <summary>The columns of any table that hold the text, besides the framework's own.</summary>
    private async Task<IReadOnlyList<string>> FindAnywhereAsync(string text)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            DECLARE @search nvarchar(max) = N'';
            SELECT @search += N'IF EXISTS (SELECT 1 FROM ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N' WHERE ' + QUOTENAME(c.name)
                + N' LIKE @like) INSERT @found VALUES (N''' + s.name + N'.' + t.name + N'.' + c.name + N''');'
            FROM sys.columns AS c
            JOIN sys.tables AS t ON t.object_id = c.object_id
            JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE TYPE_NAME(c.system_type_id) IN (N'nvarchar', N'varchar', N'nchar', N'char');
            SET @search = N'DECLARE @found TABLE (Name nvarchar(400));' + @search + N'SELECT Name FROM @found;';
            EXEC sp_executesql @search, N'@like nvarchar(400)', @like;
            """, connection);
        command.Parameters.AddWithValue("@like", $"%{text}%");
        var found = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            found.Add(reader.GetString(0));
        }

        return found;
    }

    /// <summary>A connection that sees the tenant's rows.</summary>
    private async Task<SqlConnection> OpenAsync()
    {
        var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tenant", connection);
        command.Parameters.AddWithValue("@tenant", _tenant);
        await command.ExecuteNonQueryAsync(Ct);
        return connection;
    }

    private async Task<string> RefusalAsync(string statement)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        return (await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(Ct))).Message;
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Trace);
            logging.AddProvider(_log);
        }));
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    /// <summary>Keeps everything logged, at every level.</summary>
    private sealed class LogLines : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public IReadOnlyCollection<string> Lines => _lines;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lines.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
