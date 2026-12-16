namespace Demo.Platform.Audit;

/// <summary>Who acted, as the audit log records it (D1.2l, D8.2 (3)).</summary>
public enum ActorType
{
    /// <summary>A signed-in staff member; the actor id is their membership.</summary>
    StaffMember,

    /// <summary>Platform staff, directly or through a support session.</summary>
    PlatformStaff,

    /// <summary>A storefront customer.</summary>
    Customer,

    /// <summary>A paired device acting unattended, such as a kiosk.</summary>
    Device,

    /// <summary>Work no person started: jobs, webhooks, the demo reset.</summary>
    System,

    /// <summary>A caller nobody has identified yet, such as someone signing in.</summary>
    Anonymous,
}
