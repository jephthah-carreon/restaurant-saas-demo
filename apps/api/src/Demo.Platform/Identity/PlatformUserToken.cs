using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Identity;

/// <summary>A platform account's authenticator key, recovery codes and other Identity tokens.</summary>
public sealed class PlatformUserToken : IdentityUserToken<Guid>;
