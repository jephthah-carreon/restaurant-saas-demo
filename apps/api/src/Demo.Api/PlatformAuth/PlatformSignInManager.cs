using Demo.Platform.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformAuth;

/// <summary>Identity's sign-in manager for platform staff, signing in with the platform scheme instead of the tenant one.</summary>
internal sealed class PlatformSignInManager : SignInManager<PlatformUser>
{
    public PlatformSignInManager(
        UserManager<PlatformUser> users,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<PlatformUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<PlatformUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<PlatformUser> confirmation)
        : base(users, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation) =>
        AuthenticationScheme = PlatformAuthentication.Scheme;
}
