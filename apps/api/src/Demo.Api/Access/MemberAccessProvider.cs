using Demo.Data;
using Demo.Data.Access;
using Demo.Platform.Access;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Access;

/// <summary>The signed-in member's access in the host's tenant, loaded once per request.</summary>
public interface IMemberAccessProvider
{
    /// <summary>The member's access, or <see langword="null"/> when nobody is signed in or the account has no membership.</summary>
    Task<MemberAccess?> GetAsync(CancellationToken cancellationToken);
}

internal sealed class MemberAccessProvider(IHttpContextAccessor http, UserManager<Demo.Platform.Identity.User> users, DemoDbContext db,
    ILogger<MemberAccessProvider> logger)
    : IMemberAccessProvider
{
    private Task<MemberAccess?>? _loaded;

    public Task<MemberAccess?> GetAsync(CancellationToken cancellationToken) => _loaded ??= LoadAsync(cancellationToken);

    private async Task<MemberAccess?> LoadAsync(CancellationToken cancellationToken)
    {
        var user = http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true || !Guid.TryParse(users.GetUserId(user), out var userId))
        {
            return null;
        }

        return await db.LoadMemberAccessAsync(userId, logger, cancellationToken);
    }
}

internal static class MemberAccessServiceCollectionExtensions
{
    public static IServiceCollection AddEndpointAccess(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IMemberAccessProvider, MemberAccessProvider>();
        return services;
    }
}
