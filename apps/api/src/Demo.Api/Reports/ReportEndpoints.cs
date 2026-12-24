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
            .WithDescription("By net sales or by quantity, 10 for each currency by default. Answers can be 30 seconds old.");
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
                $"products:{order}:{limit}",
                request,
                async (reports, token) =>
                {
                    var sales = await reports.ProductsAsync(request, order, token);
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

/// <summary>Which products are asked for.</summary>
public sealed record TopProductsQuery : ReportQuery
{
    /// <summary>What to sort by.</summary>
    [FromQuery(Name = "by"), Description("netSales or quantity. netSales when left out.")]
    public string? By { get; init; }

    /// <summary>Products for each currency.</summary>
    [FromQuery(Name = "limit"), Description("Products for each currency, 1 to 100; 10 when left out.")]
    public int? Limit { get; init; }
}
