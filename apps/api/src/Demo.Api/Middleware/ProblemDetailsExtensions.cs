using System.Diagnostics;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Demo.Api.Middleware;

internal static class ProblemDetailsExtensions
{
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["traceId"] =
                Activity.Current?.TraceId.ToHexString() ?? context.HttpContext.TraceIdentifier;
            AddCode(context.ProblemDetails, context.HttpContext.Response.StatusCode);
        });

        services.AddExceptionHandler<MalformedJsonExceptionHandler>();
        services.Configure<ExceptionHandlerOptions>(options =>
        {
            options.StatusCodeSelector = exception =>
                exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
            // What the caller sent wrong is answered; logged as an error, it would bury the failures of ours.
            options.SuppressDiagnosticsCallback = context => context.Exception is BadHttpRequestException;
        });
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

        return services;
    }

    /// <summary>
    /// Every problem carries a catalogued code: a framework problem (no session, no route, validation, a crash) gets the
    /// general code for its status, and a code that isn't in the catalogue is a bug that fails the request rather than
    /// reach a client. A request that accepts no JSON (only <c>text/html</c>, say) gets the framework's plain answers,
    /// without a code, since no problem writer runs for it.
    /// </summary>
    internal static void AddCode(ProblemDetails problem, int responseStatus)
    {
        var status = problem.Status ?? responseStatus;
        if (problem.Extensions.TryGetValue("code", out var code))
        {
            if (code is not string text || ErrorCatalogue.Find(text) is null)
            {
                throw new UncataloguedErrorCodeException($"Error code '{code}' isn't in the error catalogue.");
            }

            return;
        }

        var general = problem is HttpValidationProblemDetails ? ErrorCatalogue.ValidationFailed : ErrorCatalogue.ForStatus(status);
        problem.Extensions["code"] = general.Code;
        problem.Title = general.Title;
    }
}

/// <summary>A problem was written with a code the catalogue doesn't have.</summary>
internal sealed class UncataloguedErrorCodeException(string message) : Exception(message);
