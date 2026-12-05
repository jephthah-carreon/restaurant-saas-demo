using System.Text.Json;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Demo.Api.Middleware;

internal sealed class MalformedJsonExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException { InnerException: JsonException })
        {
            return ValueTask.FromResult(false);
        }

        var error = ErrorCatalogue.MalformedJson;
        httpContext.Response.StatusCode = error.Status;

        return problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Title,
                Extensions = { ["code"] = error.Code },
            },
        });
    }
}
