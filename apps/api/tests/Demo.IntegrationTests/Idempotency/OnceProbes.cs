using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;

namespace Demo.IntegrationTests.Idempotency;

/// <summary>What the test endpoint is asked to do.</summary>
/// <param name="Note">Any text: another one makes another request.</param>
/// <param name="Status">The status to answer with, or 0 to throw.</param>
public sealed record OnceRequest(string? Note, int Status = 201);

/// <summary>The test endpoint's answer: how many times this probe has run, which only the first run gets as 1.</summary>
public sealed record OnceAnswer(int Run, string? Note);

/// <summary>Counts the work an endpoint that needs an idempotency key really does.</summary>
internal static class OnceProbes
{
    private static readonly ConcurrentDictionary<string, int> _runs = new();
    private static readonly ConcurrentDictionary<string, TaskCompletionSource> _gates = new();

    public static int Runs(string name) => _runs.GetValueOrDefault(name);

    /// <summary>Makes this probe wait inside its work until the returned source completes.</summary>
    public static TaskCompletionSource Hold(string name) => _gates[name] = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<IResult> RunAsync(string name, OnceRequest request, HttpContext context, CancellationToken cancellationToken)
    {
        var run = _runs.AddOrUpdate(name, 1, (_, runs) => runs + 1);
        if (_gates.TryGetValue(name, out var gate))
        {
            await gate.Task;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (request.Status == 0)
        {
            throw new InvalidOperationException("Test failure.");
        }

        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ETag = $"\"{run}\"";
        return request.Status == 201
            ? TypedResults.Created($"/made/{run}", new OnceAnswer(run, request.Note))
            : TypedResults.StatusCode(request.Status);
    }
}
