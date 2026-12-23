using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;

namespace Demo.Api.Idempotency;

/// <summary>Marks an endpoint that must be sent an <c>Idempotency-Key</c>.</summary>
internal sealed class IdempotencyKeyRequired;

/// <summary>Idempotency keys (D15.1 (6)): a request sent twice, by a retry or a double click, does its work once.</summary>
internal static class IdempotencyExtensions
{
    /// <summary>
    /// The endpoint needs an <c>Idempotency-Key</c>. Its successful answer is kept for 24 hours and given again to the
    /// same request; a refusal keeps nothing, so the key can be sent again.
    /// </summary>
    public static TBuilder RequiresIdempotencyKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new IdempotencyKeyRequired())
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status400BadRequest, typeof(ProblemDetails), ["application/problem+json"]))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status409Conflict, typeof(ProblemDetails), ["application/problem+json"]))
            .AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = IdempotencyMiddleware.HeaderName,
                In = ParameterLocation.Header,
                Required = true,
                Description = "A new UUID for each attempt the person makes; the same one when the app retries that attempt.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
            });
            return Task.CompletedTask;
        });

    /// <summary>Runs after authorization and the CSRF checks, so a kept answer goes only to someone who may ask.</summary>
    public static IApplicationBuilder UseIdempotencyKeys(this IApplicationBuilder app) => app.UseMiddleware<IdempotencyMiddleware>();
}
