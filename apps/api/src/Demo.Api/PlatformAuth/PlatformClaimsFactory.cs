using System.Security.Claims;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformAuth;

/// <summary>Builds a platform session's principal from the account id and security stamp; sign-in adds the times.</summary>
internal sealed class PlatformClaimsFactory(UserManager<PlatformUser> users, IOptions<IdentityOptions> options)
    : IUserClaimsPrincipalFactory<PlatformUser>
{
    public async Task<ClaimsPrincipal> CreateAsync(PlatformUser user)
    {
        var claimTypes = options.Value.ClaimsIdentity;
        var identity = new ClaimsIdentity(PlatformAuthentication.Scheme, claimTypes.UserNameClaimType, claimTypes.RoleClaimType);
        identity.AddClaim(new Claim(claimTypes.UserIdClaimType, await users.GetUserIdAsync(user)));
        identity.AddClaim(new Claim(claimTypes.SecurityStampClaimType, await users.GetSecurityStampAsync(user)));
        return new ClaimsPrincipal(identity);
    }
}
