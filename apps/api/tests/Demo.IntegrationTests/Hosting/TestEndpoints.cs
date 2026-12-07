using Demo.Api.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Demo.IntegrationTests.Hosting;

internal static class TestEndpoints
{
    public static readonly DateTimeOffset SampleInstant = new(2026, 12, 5, 10, 30, 0, TimeSpan.FromHours(8));

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/test/json/echo", (JsonProbe probe) => TypedResults.Ok(probe));
        endpoints.MapGet("/test/json/sample", () => TypedResults.Ok(new JsonProbe(3, ProbeStatus.OnHold, SampleInstant, null)));
        endpoints.MapGet("/test/throw", Ok () => throw new InvalidOperationException("Test failure."));
        endpoints.MapGet("/test/request", (HttpContext context) =>
            TypedResults.Ok(new RequestProbe(context.Request.Scheme, context.Connection.RemoteIpAddress?.ToString())));
        endpoints.MapGet("/test/docs/storefront", () => TypedResults.NoContent()).WithGroupName("storefront");
        endpoints.MapGet("/test/docs/auth", () => TypedResults.NoContent()).WithGroupName("auth");

        var groups = ApiRouteGroups.Map(endpoints);
        foreach (var group in new[] { groups.Storefront, groups.Backoffice, groups.Auth, groups.Platform, groups.Webhooks })
        {
            group.MapGet("/probe", NoContent () => TypedResults.NoContent());
        }
    }
}

/// <summary>A body that exercises every JSON rule.</summary>
/// <param name="Count">A number that must be sent as a JSON number.</param>
/// <param name="Status">An enum sent as a camelCase string.</param>
/// <param name="At">An instant that must carry an offset.</param>
/// <param name="Note">An optional note, written as null when absent.</param>
public sealed record JsonProbe(int Count, ProbeStatus Status, DateTimeOffset At, string? Note);

/// <summary>A test enum with a multi-word member.</summary>
public enum ProbeStatus
{
    Active,
    OnHold,
}

/// <summary>What the API saw of the incoming request.</summary>
/// <param name="Scheme">The request scheme after forwarded headers.</param>
/// <param name="RemoteIp">The client address after forwarded headers.</param>
public sealed record RequestProbe(string Scheme, string? RemoteIp);
