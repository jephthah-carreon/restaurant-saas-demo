using System.Globalization;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.Reports;
using Demo.Api.Tenancy;
using Demo.Features.Performance;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Performance;

/// <summary>
/// Reads a report of the restaurant with a million orders in three ways and measures each (D13.1). No other restaurant has
/// the permission it needs.
/// </summary>
internal static class PerformanceEndpoints
{
    public static void Map(RouteGroupBuilder backoffice)
    {
        var performance = backoffice.MapGroup("/performance")
            .WithTags("Performance")
            .RequirePermission(Permissions.Performance.Run)
            .RequireAllStores()
            .NeverCached();
        performance.MapGet("", async (ReportComparisons comparisons, CancellationToken cancellationToken) =>
                TypedResults.Ok(ComparedDatabaseResponse.Of(await comparisons.DatabaseAsync(cancellationToken))))
            .WithSummary("The database the comparisons run on");
        performance.MapGet("/comparison", Read)
            .WithSummary("The last comparison of a report")
            .WithDescription("Ask again until state isn't running. Server-Timing has the median time of each way.")
            .ProducesValidationProblem();
        performance.MapPost("/comparison", Start)
            .WithMetadata(new ChangesNothing())
            .WithSummary("Compare a report read in three ways")
            .WithDescription("Runs in the background: 202, then read it with GET. A result less than a minute old is given again with 200. "
                + "One runs at a time, 409 while it is another, and a member starts one in 10 seconds, 429 before that.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static Results<Ok<ComparisonResponse>, ValidationProblem> Read(
        [AsParameters] ComparisonQuery query, ComparisonRuns runs, ITenantContext tenant, HttpContext context)
    {
        if (Request(query.Report, query.Years ?? 1, out var errors) is not { } request)
        {
            return ApiProblems.Validation(errors);
        }

        return TypedResults.Ok(Answer(runs, tenant, request, context));
    }

    private static async Task<Results<Accepted<ComparisonResponse>, Ok<ComparisonResponse>, ValidationProblem, ProblemHttpResult>> Start(
        StartComparisonRequest body, ComparisonRuns runs, ITenantContext tenant, IMemberAccessProvider members, IServiceScopeFactory scopes, HttpContext context,
        CancellationToken cancellationToken)
    {
        if (Request(body.Report, body.Years, out var errors) is not { } request)
        {
            return ApiProblems.Validation(errors);
        }

        var member = await members.GetAsync(cancellationToken) ?? throw new InvalidOperationException("A performance.run endpoint ran without a member.");
        var tenantId = tenant.TenantId!.Value;
        var start = runs.Start(tenantId, request, member.MembershipId, async (onStep, stopping) =>
        {
            // It goes on after the request that started it.
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
            return await scope.ServiceProvider.GetRequiredService<ReportComparisons>().RunAsync(request, onStep, stopping);
        });
        switch (start.Outcome)
        {
            case StartOutcome.Busy:
                return ApiProblems.For(ErrorCatalogue.ComparisonRunning, "Another run is in progress. Try again when it is done.");
            case StartOutcome.TooSoon:
                context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(start.Wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ApiProblems.For(ErrorCatalogue.RateLimited, "You just started a run. Try again in a few seconds.");
            case StartOutcome.Fresh:
                return TypedResults.Ok(Answer(runs, tenant, request, context));
            default:
                return TypedResults.Accepted((string?)null, Answer(runs, tenant, request, context));
        }
    }

    private static ComparisonResponse Answer(ComparisonRuns runs, ITenantContext tenant, ComparisonRequest request, HttpContext context)
    {
        var progress = runs.Find(tenant.TenantId!.Value, request);
        if (progress?.Result is { } result)
        {
            context.Response.Headers["Server-Timing"] = string.Join(
                ", ", result.Ways.Select(way => string.Create(CultureInfo.InvariantCulture, $"{way.Way.ToString().ToLowerInvariant()};dur={way.MedianMs}")));
        }

        return ComparisonResponse.Of(progress);
    }

    private static ComparisonRequest? Request(string? report, int years, out Dictionary<string, string[]> errors)
    {
        errors = [];
        var compared = ReadReportQuery.Value(report, "report", ComparedReport.Days, errors);
        if (!ComparisonRequest.Periods.Contains(years))
        {
            errors["years"] = [$"Use one of {string.Join(", ", ComparisonRequest.Periods)}."];
        }

        return errors.Count == 0 ? new(compared, years) : null;
    }
}
