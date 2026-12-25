using System.ComponentModel;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Features.Reporting;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Demo.Api.Reports;

/// <summary>What the stores sold (D12.2).</summary>
internal static class ReportEndpoints
{
    private const int DefaultProducts = 10;
    private const int MaxProducts = 100;

    public static void Map(RouteGroupBuilder backoffice)
    {
        var reports = backoffice.MapGroup("/reports")
            .WithTags("Reports")
            .RequirePermission(Permissions.Reports.Read)
            .NeverCached()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        reports.MapGet("/dashboard", DashboardAsync)
            .WithSummary("The sales of a period")
            .WithDescription("The figures, their trend, and the sales by source, order type, store, hour and tax. With compare=true also the figures of the days before: "
                + "today against the same weekday last week up to this hour, yesterday and the last 7 days against a week earlier, months against the month before, "
                + "12 months against the 12 before. They are null while the summaries don't have those days yet. A custom period can't be compared and answers 400. Answers can be 30 seconds old.");
        reports.MapGet("/top-products", TopProductsAsync)
            .WithSummary("What sold the most in a period")
            .WithDescription("By net sales or by quantity, 10 for each currency by default. A combo counts as the items in it, or as one product with combos=whole. Answers can be 30 seconds old.");

        reports.MapGet("/sales-by-day", (
                [AsParameters] ReportQuery query, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, ReportCache cache, TimeProvider timeProvider, CancellationToken cancellationToken) =>
            ReportAsync("days", query, db, members, tenant, cache, timeProvider, static async (reports, request, token) => DayReportResponse.Of(await reports.DaysAsync(request, token)), cancellationToken))
            .WithSummary("The sales of each trading day")
            .WithDescription("Every day of the period so far, with the same figures as the dashboard and their total. Answers can be 30 seconds old.");
        reports.MapGet("/products", (
                [AsParameters] ProductReportQuery query, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, ReportCache cache, TimeProvider timeProvider, CancellationToken cancellationToken) =>
            ProductReportAsync(query, db, members, tenant, cache, timeProvider, cancellationToken))
            .WithSummary("The sales of each product")
            .WithDescription("Every item with sales or refunds in the period, the most net sales first, with their total. A combo counts as the items in it, or as one product with combos=whole; the total net sales are the same. Answers can be 30 seconds old.");
        reports.MapGet("/taxes", (
                [AsParameters] ReportQuery query, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, ReportCache cache, TimeProvider timeProvider, CancellationToken cancellationToken) =>
            ReportAsync("taxes", query, db, members, tenant, cache, timeProvider, static async (reports, request, token) => TaxReportResponse.Of(await reports.TaxesAsync(request, token)), cancellationToken))
            .WithSummary("The taxes of a period")
            .WithDescription("What was collected of each tax at each rate, what of it went back and what is left. A refund counts on the day it was given back. Answers can be 30 seconds old.");
        reports.MapGet("/refunds", (
                [AsParameters] ReportQuery query, DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, ReportCache cache, TimeProvider timeProvider, CancellationToken cancellationToken) =>
            ReportAsync("refunds", query, db, members, tenant, cache, timeProvider, static async (reports, request, token) => RefundReportResponse.Of(await reports.RefundsAsync(request, token)), cancellationToken))
            .WithSummary("Refunds by reason and discounts")
            .WithDescription("What was given back for each reason, and what each promo code and the staff took off. Notes and what staff wrote aren't in it. Answers can be 30 seconds old. In the restaurant with a million orders all visitors share a few a minute, 429 after that.")
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AddEndpointFilter(static (context, next) => context.HttpContext.RequestServices.GetRequiredService<LiveReportLimit>().InvokeAsync(context, next));
    }

    /// <summary>Answers a report that takes nothing but a period and stores.</summary>
    private static async Task<Results<Ok<T>, ValidationProblem, ProblemHttpResult>> ReportAsync<T>(
        string name,
        ReportQuery query,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        ReportCache cache,
        TimeProvider timeProvider,
        Func<SalesReports, ReportRequest, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        var (request, errors) = await ReadReportQuery.ReadAsync(query, db, await members.GetAsync(cancellationToken), tenant.TenantId!.Value, timeProvider.GetUtcNow(), cancellationToken);
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        return request is null
            ? MemberStores.NotFound()
            : TypedResults.Ok(await cache.GetAsync(name, request, (reports, token) => read(reports, request, token), cancellationToken));
    }

    private static async Task<Results<Ok<ProductReportResponse>, ValidationProblem, ProblemHttpResult>> ProductReportAsync(
        ProductReportQuery query,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        ReportCache cache,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var (request, errors) = await ReadReportQuery.ReadAsync(query, db, await members.GetAsync(cancellationToken), tenant.TenantId!.Value, timeProvider.GetUtcNow(), cancellationToken);
        var combos = ReadReportQuery.Value(query.Combos, "combos", ComboCounting.Parts, errors);
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        return request is null
            ? MemberStores.NotFound()
            : TypedResults.Ok(await cache.GetAsync(
                $"product-report:{combos}",
                request,
                async (reports, token) => ProductReportResponse.Of(await reports.ProductsAsync(request, ProductOrder.NetSales, combos, token)),
                cancellationToken));
    }

    private static async Task<Results<Ok<DashboardResponse>, ValidationProblem, ProblemHttpResult>> DashboardAsync(
        [AsParameters] DashboardQuery query,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        ReportCache cache,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var (request, errors) = await ReadReportQuery.ReadAsync(query, db, await members.GetAsync(cancellationToken), tenant.TenantId!.Value, timeProvider.GetUtcNow(), cancellationToken);
        var compare = query.Compare ?? false;
        if (compare && request?.Period == ReportPeriod.Custom)
        {
            errors["compare"] = ["Days you chose can't be compared."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        return request is null
            ? MemberStores.NotFound()
            : TypedResults.Ok(await cache.GetAsync(
                $"dashboard:{compare}",
                request,
                async (reports, token) => DashboardResponse.Of(await reports.DashboardAsync(request, compare, token)),
                cancellationToken));
    }

    private static async Task<Results<Ok<TopProductsResponse>, ValidationProblem, ProblemHttpResult>> TopProductsAsync(
        [AsParameters] TopProductsQuery query,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        ReportCache cache,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var (request, errors) = await ReadReportQuery.ReadAsync(query, db, await members.GetAsync(cancellationToken), tenant.TenantId!.Value, timeProvider.GetUtcNow(), cancellationToken);
        var order = ReadReportQuery.Value(query.By, "by", ProductOrder.NetSales, errors);
        var combos = ReadReportQuery.Value(query.Combos, "combos", ComboCounting.Parts, errors);
        var limit = query.Limit ?? DefaultProducts;
        if (limit is < 1 or > MaxProducts)
        {
            errors["limit"] = [$"Ask for 1 to {MaxProducts} products."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        return request is null
            ? MemberStores.NotFound()
            : TypedResults.Ok(await cache.GetAsync(
                $"products:{order}:{combos}:{limit}",
                request,
                async (reports, token) =>
                {
                    var sales = await reports.ProductsAsync(request, order, combos, token);
                    return new TopProductsResponse(
                        sales.From,
                        sales.To,
                        DashboardResponse.Utc(sales.ChangesUpToUtc),
                        [.. sales.Products.GroupBy(product => product.Currency).SelectMany(group => group.Take(limit)).Select(ProductSalesResponse.Of)]);
                },
                cancellationToken));
    }
}

/// <summary>What the dashboard is asked for.</summary>
public sealed record DashboardQuery : ReportQuery
{
    /// <summary>Whether to read the days before too.</summary>
    [FromQuery(Name = "compare"), Description("true for the figures of the days before too.")]
    public bool? Compare { get; init; }
}

/// <summary>What the product report is asked for.</summary>
public sealed record ProductReportQuery : ReportQuery
{
    internal const string CombosDescription = "parts to count a combo as the items in it, whole to count it as one product. parts when left out.";

    /// <summary>How to count combos.</summary>
    [FromQuery(Name = "combos"), Description(CombosDescription)]
    public string? Combos { get; init; }
}

/// <summary>Which products are asked for.</summary>
public sealed record TopProductsQuery : ReportQuery
{
    /// <summary>What to sort by.</summary>
    [FromQuery(Name = "by"), Description("netSales or quantity. netSales when left out.")]
    public string? By { get; init; }

    /// <summary>How to count combos.</summary>
    [FromQuery(Name = "combos"), Description(ProductReportQuery.CombosDescription)]
    public string? Combos { get; init; }

    /// <summary>Products for each currency.</summary>
    [FromQuery(Name = "limit"), Description("Products for each currency, 1 to 100; 10 when left out.")]
    public int? Limit { get; init; }
}
