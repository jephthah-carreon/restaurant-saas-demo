namespace Demo.Platform.Tenancy;

/// <summary>What a request's host name serves.</summary>
public enum HostKind
{
    /// <summary>The bare base domain: the landing site and incoming webhooks.</summary>
    Landing,

    /// <summary><c>admin.</c> under the base domain: the platform console.</summary>
    Platform,

    /// <summary>Any other host: a tenant's, if a <see cref="TenantHost"/> row names it.</summary>
    Tenant,
}
