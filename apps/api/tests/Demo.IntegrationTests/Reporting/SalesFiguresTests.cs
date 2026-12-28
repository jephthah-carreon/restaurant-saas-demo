using Demo.Data;
using Demo.Features.Ordering;
using Demo.Features.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Reporting;

/// <summary>The figures of the reports, worked out from the orders by the database (D12.2 (1)). Every expected amount is worked out by hand.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SalesFiguresTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateOnly _day = new(2026, 12, 23);
    private static readonly DateOnly _next = new(2026, 12, 24);

    /// <summary>20.00 of food and 10.00 that isn't taxed, 6.00 off, with delivery and a tip: 33.72.</summary>
    private static readonly Sale _american = new(_day, 13, [new(0, 1, 2000), new(1, 1, 1000, TaxCategoryKind.NonTaxable)])
    {
        Type = OrderType.Delivery,
        Discount = 600,
        DeliveryFee = 499,
        Tip = 300,
    };

    /// <summary>44.00 of food and 10.00 without GST, 10.80 off, with delivery: 48.70, of which 3.70 is GST.</summary>
    private static readonly Sale _australian = new(_day, 13, [new(0, 2, 2200), new(1, 1, 1000, TaxCategoryKind.NonTaxable)])
    {
        Type = OrderType.Delivery,
        Discount = 1080,
        DeliveryFee = 550,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Figures_of_prices_without_tax_add_up_to_what_was_paid()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "us", TaxPresets.Austin);
        await SalesRows.SellAsync(sql, place, _american);

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.Currency, figures.Orders, figures.Refunds).ShouldBe(("USD", 1, 0));
        (figures.GrossMinor, figures.DiscountMinor, figures.RefundMinor, figures.NetMinor).ShouldBe((3000, 600, 0, 2400));
        (figures.TaxMinor, figures.TipMinor, figures.FeeMinor, figures.CollectedMinor).ShouldBe((173, 300, 499, 3372));
    }

    [Fact]
    public async Task Tax_inside_the_prices_is_taken_out_of_every_figure_but_the_tax()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _australian);

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.GrossMinor, figures.DiscountMinor, figures.NetMinor).ShouldBe((5000, 1000, 4000));
        (figures.TaxMinor, figures.FeeMinor, figures.CollectedMinor).ShouldBe((370, 500, 4870));
    }

    [Fact]
    public async Task A_refund_counts_on_its_own_day_and_hour_and_takes_each_part_from_its_own_figure()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _australian with { Tip = 200 }, order =>
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));

        var sold = (await FiguresAsync(place, _day)).ShouldHaveSingleItem();
        var back = (await FiguresAsync(place, _next)).ShouldHaveSingleItem();
        var hours = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.SalesEntries.OrderBy(entry => entry.BusinessDate)
            .Select(entry => new { entry.LocalHour, entry.Orders, entry.Refunds }).ToListAsync(Ct));

        (sold.NetMinor, sold.CollectedMinor).ShouldBe((4000, 5070));
        (back.Orders, back.Refunds, back.GrossMinor, back.RefundMinor, back.NetMinor).ShouldBe((0, 1, 0, 4000, -4000));
        (back.TaxMinor, back.TipMinor, back.FeeMinor, back.CollectedMinor).ShouldBe((-370, -200, -500, -5070));
        hours.Select(entry => (entry.LocalHour, entry.Orders, entry.Refunds)).ShouldBe([(13, 1, 0), (9, 0, 1)]);
    }

    [Fact]
    public async Task What_was_never_sold_or_went_back_unused_counts_for_nothing()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "us", TaxPresets.Austin);
        await SalesRows.SellAsync(sql, place, _american with { IsPaid = false });
        await SalesRows.SellAsync(sql, place, _american with { IsPaid = false }, order => order.ExpireUnpaid(order.PlacedAtUtc));
        await SalesRows.SellAsync(sql, place, _american with { IsPaid = false }, order =>
        {
            order.CancelUnpaid(order.PlacedAtUtc, ActorType.System);
            order.ReturnUnused(order.Payments[0], new(_day, 13));
        });
        await SalesRows.SellAsync(sql, place, _american, order =>
        {
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _day, 14);
            order.CancelPaid(order.PlacedAtUtc, ActorType.System, null);
        });

        (await FiguresAsync(place)).ShouldBeEmpty();
        (await SalesRows.InTenantAsync(sql, place.TenantId, db => db.ProductEntries.CountAsync(Ct))).ShouldBe(0);
        (await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.CountAsync(Ct))).ShouldBe(0);
    }

    [Theory]
    [InlineData(RefundStatus.Pending, 0)]
    [InlineData(RefundStatus.Succeeded, 0)]
    [InlineData(RefundStatus.Failed, 2400)]
    public async Task A_refund_counts_unless_it_failed(RefundStatus status, long net)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "us", TaxPresets.Austin);
        await SalesRows.SellAsync(sql, place, _american, order =>
            order.Settle(SalesRows.GiveBack(order, OrderRefunding.Everything(order), _day, 14), status));

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.NetMinor, figures.CollectedMinor).ShouldBe((net, net == 0 ? 0 : 3372));
        (await SalesRows.InTenantAsync(sql, place.TenantId, db => db.ProductEntries.SumAsync(entry => entry.Quantity - entry.RefundedQuantity, Ct)))
            .ShouldBe(net == 0 ? 0 : 2);
        (await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.SumAsync(entry => entry.TaxMinor - entry.TaxRefundMinor, Ct)))
            .ShouldBe(net == 0 ? 0 : 173);
    }

    [Fact]
    public async Task A_payment_that_went_back_unused_takes_nothing_from_the_order_that_another_one_paid()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "us", TaxPresets.Austin);
        var id = await SalesRows.SellAsync(sql, place, _american, order =>
            order.Payments.Add(new() { Provider = "test", ProviderPaymentId = "pay_late", AmountMinor = 5000, Status = PaymentState.Succeeded }));
        await SalesRows.ChangeAsync(sql, place, id, order => order.ReturnUnused(order.Payments.Single(payment => payment.AmountMinor == 5000), new(_day, 14)));

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.Orders, figures.Refunds, figures.NetMinor, figures.CollectedMinor).ShouldBe((1, 0, 2400, 3372));
    }

    [Fact]
    public async Task Products_show_what_was_sold_and_given_back_of_each_without_charges()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _australian, order =>
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1, [order.Lines[2].Id] = 1 }, 0), _next, 9));

        var products = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.ProductEntries
            .GroupBy(entry => entry.MenuItemId)
            .Select(entries => new
            {
                Item = entries.Key,
                Quantity = entries.Sum(entry => entry.Quantity),
                Refunded = entries.Sum(entry => entry.RefundedQuantity),
                Gross = entries.Sum(entry => entry.GrossMinor),
                Discount = entries.Sum(entry => entry.DiscountMinor),
                Refund = entries.Sum(entry => entry.RefundMinor),
            })
            .ToDictionaryAsync(entry => entry.Item, Ct));

        products.Count.ShouldBe(2);
        var food = products[place.Items[0]];
        (food.Quantity, food.Refunded, food.Gross, food.Discount, food.Refund).ShouldBe((2, 1, 4000, 800, 1600));
        var other = products[place.Items[1]];
        (other.Quantity, other.Refunded, other.Gross, other.Discount, other.Refund).ShouldBe((1, 0, 1000, 200, 0));
    }

    [Fact]
    public async Task Each_tax_shows_what_it_was_on_and_what_of_it_went_back()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _australian, order =>
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1, [order.Lines[1].Id] = 1 }, 0), _next, 9));

        var taxes = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.OrderBy(entry => entry.BusinessDate).ToListAsync(Ct));

        taxes.Select(tax => (tax.BusinessDate, tax.Code, tax.Name, tax.Rate, tax.TaxableMinor, tax.TaxMinor, tax.TaxableRefundMinor, tax.TaxRefundMinor)).ShouldBe(
        [
            (_day, "AU_GST", "GST", 0.1m, 3700, 370, 0, 0),
            (_next, "AU_GST", "GST", 0.1m, 0, 0, 1600, 160),
        ]);
    }

    [Fact]
    public async Task A_line_taxed_in_part_gives_back_the_same_taxable_part_as_it_sold()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 600), new(1, 1, 400, TaxCategoryKind.NonTaxable)]), order =>
        {
            SalesRows.TaxInPart(order);
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9);
        });

        var taxes = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.OrderBy(entry => entry.BusinessDate).ToListAsync(Ct));

        taxes.Select(tax => (tax.TaxableMinor, tax.TaxMinor, tax.TaxableRefundMinor, tax.TaxRefundMinor)).ShouldBe([(545, 55, 0, 0), (0, 0, 545, 55)]);
    }

    [Theory]
    [InlineData("au")]
    [InlineData("us")]
    public async Task A_line_taxed_in_part_that_goes_back_in_parts_leaves_nothing_taxable(string market)
    {
        var place = await SalesRows.AddPlaceAsync(sql, market, market == "au" ? TaxPresets.Sydney : TaxPresets.Austin);
        var id = await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 333), new(1, 1, 667, TaxCategoryKind.NonTaxable)]), order =>
        {
            SalesRows.TaxInPart(order);
            SalesRows.GiveBack(order, OrderRefunding.OfAmount(order, order.TotalMinor / 2, 0), _day, 14);
        });
        await SalesRows.ChangeAsync(sql, place, id, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));

        var taxes = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.ToListAsync(Ct));

        taxes.Count.ShouldBe(3);
        taxes.Sum(tax => tax.TaxableRefundMinor).ShouldBe(taxes.Sum(tax => tax.TaxableMinor));
        taxes.Sum(tax => tax.TaxRefundMinor).ShouldBe(taxes.Sum(tax => tax.TaxMinor));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(999)]
    public async Task A_discount_on_a_line_taxed_in_part_holds_the_tax_of_that_part_only(long discount)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(
            sql, place, new(_day, 13, [new(0, 1, 600), new(1, 1, 400, TaxCategoryKind.NonTaxable)]) { Discount = discount, DeliveryFee = 550 }, SalesRows.TaxInPart);

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        figures.GrossMinor.ShouldBeInRange(945, 946, "10.00 less the tax inside 6.00 of it, which is 9.4545");
        (figures.NetMinor, figures.DiscountMinor, figures.FeeMinor).ShouldBe((1000 - discount, figures.GrossMinor - figures.NetMinor, 500));
    }

    [Theory]
    [InlineData(1100, 1000, 1000)]
    [InlineData(550, 1000, 500)]
    public async Task An_older_order_has_only_what_its_discount_left_to_go_by(long discount, long gross, long withoutTax)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 1100)]) { Discount = discount, DeliveryFee = 550 });
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        await using (var command = new SqlCommand("UPDATE app.OrderLineTax SET UndiscountedMinor = NULL", connection))
        {
            (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(2);
        }

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.GrossMinor, figures.DiscountMinor).ShouldBe((gross, withoutTax));
    }

    [Fact]
    public async Task Taxes_on_top_of_prices_are_kept_apart()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "chicago", TaxPresets.Chicago);
        await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 10_000), new(1, 1, 1_000, TaxCategoryKind.SoftDrink)]));

        var taxes = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.ToDictionaryAsync(tax => tax.Code, tax => new { tax.TaxableMinor, tax.TaxMinor }, Ct));

        taxes["IL_SALES"].ShouldBe(new { TaxableMinor = 11_000L, TaxMinor = 1_155L });
        taxes["CHI_SOFT_DRINK"].ShouldBe(new { TaxableMinor = 1_000L, TaxMinor = 30L });
        (await FiguresAsync(place)).ShouldHaveSingleItem().TaxMinor.ShouldBe(taxes.Values.Sum(tax => tax.TaxMinor));
    }

    [Fact]
    public async Task An_order_with_everything_off_counts_with_nothing_net()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 1100)]) { Discount = 1100, DeliveryFee = 550 });

        var figures = (await FiguresAsync(place)).ShouldHaveSingleItem();

        (figures.Orders, figures.NetMinor, figures.FeeMinor, figures.TaxMinor, figures.CollectedMinor).ShouldBe((1, 0, 500, 50, 550));
        (figures.GrossMinor, figures.DiscountMinor).ShouldBe((1000, 1000));
    }

    [Fact]
    public async Task A_discount_by_staff_that_takes_everything_off_leaves_nothing_net_when_the_fee_goes_back_too()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        var id = await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 1100)]) { DeliveryFee = 550, IsPaid = false }, order =>
        {
            OrderDiscounting.TakeOff(order, Money.FromMinor(1100, order.Currency));
            order.Payments[0] = new() { Provider = "test", ProviderPaymentId = "pay_less", AmountMinor = order.TotalMinor, Status = PaymentState.Succeeded };
            order.MarkPaid(order.PlacedAtUtc, ActorType.System);
        });
        await SalesRows.ChangeAsync(sql, place, id, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));

        var sold = (await FiguresAsync(place, _day)).ShouldHaveSingleItem();
        var taxes = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.TaxEntries.OrderBy(entry => entry.BusinessDate).ToListAsync(Ct));

        (sold.GrossMinor, sold.DiscountMinor, sold.FeeMinor, sold.CollectedMinor).ShouldBe((1000, 1000, 500, 550));
        taxes.Select(tax => (tax.TaxableMinor, tax.TaxableRefundMinor)).ShouldBe([(500, 0), (0, 500)]);
    }

    [Theory]
    [InlineData(DbLogin.TenantApi)]
    [InlineData(DbLogin.Jobs)]
    public async Task A_restaurant_sees_its_own_figures_only(DbLogin login)
    {
        var (mine, theirs) = (await SalesRows.AddPlaceAsync(sql, "mine", TaxPresets.Austin), await SalesRows.AddPlaceAsync(sql, "theirs", TaxPresets.Austin));
        await SalesRows.SellAsync(sql, mine, _american);
        await SalesRows.SellAsync(sql, theirs, _american with { Tip = 0 }, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _day, 14));

        var seen = await SalesRows.InTenantAsync(sql, mine.TenantId, login, async db => (
            Sales: await db.SalesEntries.Select(entry => entry.TenantId).Distinct().ToListAsync(Ct),
            Products: await db.ProductEntries.Select(entry => entry.TenantId).Distinct().ToListAsync(Ct),
            Taxes: await db.TaxEntries.Select(entry => entry.TenantId).Distinct().ToListAsync(Ct)));

        seen.Sales.ShouldBe([mine.TenantId]);
        seen.Products.ShouldBe([mine.TenantId]);
        seen.Taxes.ShouldBe([mine.TenantId]);
    }

    [Fact]
    public async Task Row_level_security_covers_the_figures_without_the_query_filter()
    {
        var (mine, theirs) = (await SalesRows.AddPlaceAsync(sql, "mine", TaxPresets.Austin), await SalesRows.AddPlaceAsync(sql, "theirs", TaxPresets.Austin));
        await SalesRows.SellAsync(sql, mine, _american);
        await SalesRows.SellAsync(sql, theirs, _american, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _day, 14));

        var seen = await SalesRows.InTenantAsync(sql, mine.TenantId, async db => (List<Guid>)
        [
            .. await db.SalesEntries.IgnoreTenantFilter().Select(entry => entry.TenantId).ToListAsync(Ct),
            .. await db.ProductEntries.IgnoreTenantFilter().Select(entry => entry.TenantId).ToListAsync(Ct),
            .. await db.TaxEntries.IgnoreTenantFilter().Select(entry => entry.TenantId).ToListAsync(Ct),
        ]);

        seen.Distinct().ShouldBe([mine.TenantId]);
    }

    [Fact]
    public async Task A_member_of_one_store_sees_that_stores_figures_only()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "us", TaxPresets.Austin, stores: 2);
        await SalesRows.SellAsync(sql, place, _american);
        await SalesRows.SellAsync(sql, place, _american with { Store = 1, Tip = 0 });
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(place.TenantId);
        scope.ServiceProvider.GetRequiredService<StoreScopeContext>().Use(StoreScope.Only(place.Stores[1]));
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();

        (await db.SalesEntries.Totals().ToListAsync(Ct)).ShouldHaveSingleItem().CollectedMinor.ShouldBe(3072);
        (await db.ProductEntries.Select(entry => entry.StoreId).Distinct().ToListAsync(Ct)).ShouldBe([place.Stores[1]]);
        (await db.TaxEntries.Select(entry => entry.StoreId).Distinct().ToListAsync(Ct)).ShouldBe([place.Stores[1]]);
    }

    private Task<List<SalesFigures>> FiguresAsync(SalesPlace place, DateOnly? day = null) => SalesRows.InTenantAsync(sql, place.TenantId, db =>
        db.SalesEntries.Where(entry => day == null || entry.BusinessDate == day).Totals().ToListAsync(Ct));
}
