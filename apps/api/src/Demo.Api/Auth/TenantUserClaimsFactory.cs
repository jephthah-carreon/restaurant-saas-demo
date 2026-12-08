using System.Security.Claims;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.Auth;

/// <summary>
/// Builds the cookie's principal from the account id and security stamp only; the tenant and session claims are added at
/// sign-in. Names, email and permissions stay out of the cookie and are loaded per request (D7.5).
/// </summary>
internal sealed class TenantUserClaimsFactory(UserManager<User> users, IOptions<IdentityOptions> options)
    : IUserClaimsPrincipalFactory<User>
{
    public async Task<ClaimsPrincipal> CreateAsync(User user)
    {
        var claimTypes = options.Value.ClaimsIdentity;
        var identity = new ClaimsIdentity(IdentityConstants.ApplicationScheme, claimTypes.UserNameClaimType, claimTypes.RoleClaimType);
        identity.AddClaim(new Claim(claimTypes.UserIdClaimType, await users.GetUserIdAsync(user)));
        identity.AddClaim(new Claim(claimTypes.SecurityStampClaimType, await users.GetSecurityStampAsync(user)));
        return new ClaimsPrincipal(identity);
    }
}
