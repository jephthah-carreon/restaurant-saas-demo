using Demo.Data.Audit;
using Demo.Data.Connections;
using Demo.Data.Customers;
using Demo.Data.Email;
using Demo.Data.Interceptors;
using Demo.Data.Messaging;
using Demo.Data.Support;
using Demo.Data.Tenancy;
using Demo.Platform.Access;
using Demo.Platform.Actors;
using Demo.Platform.Audit;
using Demo.Platform.Email;
using Demo.Platform.Messaging;
using Demo.Platform.Security;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Demo.Data;

public static class DataServiceCollectionExtensions
{
    /// <summary>Registers the connection factory, the tenant catalog, the tenant host lookup, Identity's store options and <see cref="DemoDbContext"/>.</summary>
    public static IServiceCollection AddDemoData(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
        services.TryAddSingleton<ITenantCatalog, TenantCatalog>();
        services.AddHybridCache();
        services.TryAddSingleton<ITenantHostLookup, TenantHostLookup>();
        services.TryAddScoped<AuditContextHolder>();
        services.TryAddScoped<ICurrentActor, AuditActor>();
        services.TryAddScoped<DatabaseLoginContext>();
        services.TryAddScoped<TenantContext>();
        services.TryAddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        services.TryAddScoped<PlanLimits>();
        services.TryAddScoped<StoreScopeContext>();
        services.TryAddScoped<IStoreScopeContext>(provider => provider.GetRequiredService<StoreScopeContext>());
        services.TryAddSingleton<TenantStampingInterceptor>();
        services.TryAddScoped<StandardColumnsInterceptor>();
        services.TryAddSingleton<StoreScopeInterceptor>();
        services.TryAddScoped<AuditInterceptor>();
        services.TryAddScoped<IAuditWriter, AuditWriter>();
        services.TryAddScoped<BulkAudit>();
        services.TryAddScoped<CustomerErasing>();
        services.TryAddScoped<SupportSessions>();
        services.TryAddScoped<SupportVisits>();
        services.TryAddScoped<TenantNoticeReads>();
        services.TryAddSingleton<ISigningKeyProvider, ConfiguredSigningKeys>();
        services.TryAddScoped<AuditChainInterceptor>();
        services.TryAddScoped<AuditChainVerifier>();
        services.TryAddScoped<IOutbox, Outbox>();
        services.TryAddScoped<IWebhookInbox, WebhookInbox>();
        services.TryAddScoped<IEmailOutbox, EmailOutbox>();
        services.TryAddSingleton<OutboxSignal>();
        services.TryAddSingleton<ChangeAnnouncingInterceptor>();
        services.TryAddScoped<OutboxSignalInterceptor>();
        services.Configure<IdentityOptions>(options => DemoDbContextOptions.ConfigureIdentityStore(options.Stores));

        services.AddDbContext<DemoDbContext>((provider, options) => DemoDbContextOptions
            .Configure(options, provider.GetRequiredService<IDbConnectionFactory>(), provider.GetRequiredService<DatabaseLoginContext>())
            .AddInterceptors(
                new TenantDatabaseInterceptor(provider.GetRequiredService<IDbConnectionFactory>(), provider.GetRequiredService<ITenantCatalog>(), provider.GetRequiredService<DatabaseLoginContext>()),
                provider.GetRequiredService<TenantStampingInterceptor>(),
                provider.GetRequiredService<StoreScopeInterceptor>(),
                provider.GetRequiredService<StandardColumnsInterceptor>(),
                provider.GetRequiredService<ChangeAnnouncingInterceptor>(),
                provider.GetRequiredService<AuditInterceptor>(),
                provider.GetRequiredService<AuditChainInterceptor>(),
                // After the chain interceptor: it commits its own transaction first, so the signal sees the save committed.
                provider.GetRequiredService<OutboxSignalInterceptor>()));

        return services;
    }
}
