using System.Security.Cryptography;
using System.Text;
using Demo.Features.Reporting;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Caching.Hybrid;

namespace Demo.Api.Reports;

/// <summary>
/// Keeps an answer for half a minute, so a dashboard that many people watch is worked out once (D12.1 (7)). The key has
/// the restaurant and every store in it: whoever sees fewer stores never gets the figures of more.
/// </summary>
internal sealed class ReportCache(HybridCache cache, IServiceScopeFactory scopeFactory)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private static readonly HybridCacheEntryOptions _entry = new() { Expiration = Lifetime, LocalCacheExpiration = Lifetime };

    /// <param name="name">Which answer it is, with everything it depends on besides the request.</param>
    /// <param name="request">The stores and the period.</param>
    /// <param name="read">Works it out.</param>
    /// <param name="cancellationToken">Stops waiting for it.</param>
    public ValueTask<T> GetAsync<T>(
        string name, ReportRequest request, Func<SalesReports, CancellationToken, Task<T>> read, CancellationToken cancellationToken) => cache.GetOrCreateAsync(
        Key(name, request),
        (scopeFactory, request.TenantId, read),
        static async (state, token) =>
        {
            // Others may wait for the same answer, so it can't hang on the request that asked first.
            await using var scope = state.scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(state.TenantId);
            return await state.read(scope.ServiceProvider.GetRequiredService<SalesReports>(), token);
        },
        _entry,
        cancellationToken: cancellationToken);

    /// <summary>A key can't be as long as a list of stores.</summary>
    internal static string Key(string name, ReportRequest request)
    {
        var stores = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', request.Stores.Order()))));
        return $"report:{name}:{request.TenantId:N}:{request.Period}:{request.Chosen?.From:O}:{request.Chosen?.To:O}:{stores}";
    }
}
