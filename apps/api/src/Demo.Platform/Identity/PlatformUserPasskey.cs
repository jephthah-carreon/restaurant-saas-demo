using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Identity;

/// <summary>A platform account's passkey, registered for the admin host (D7.3 (4)).</summary>
public sealed class PlatformUserPasskey : IdentityUserPasskey<Guid>;
