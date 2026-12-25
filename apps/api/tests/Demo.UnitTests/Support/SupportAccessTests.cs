using Demo.Platform.Access;

namespace Demo.UnitTests.Support;

public sealed class SupportAccessTests
{
    [Fact]
    public void Platform_support_holds_the_back_office_but_nothing_sensitive_or_role_changing()
    {
        SupportAccess.Granted.ShouldContain(Permissions.Menus.Write);
        SupportAccess.Granted.ShouldContain(Permissions.Orders.Read);
        SupportAccess.Granted.ShouldContain(Permissions.Staff.Read);
        // Sensitive, and theirs all the same (D9.5 (4)).
        SupportAccess.Granted.ShouldContain(Permissions.Customers.Erase);
        SupportAccess.Granted.ShouldNotContain(Permissions.Orders.Refund);
        SupportAccess.Granted.ShouldNotContain(Permissions.Payments.SettingsWrite);
        SupportAccess.Granted.ShouldNotContain(Permissions.Audit.Read);
        SupportAccess.Granted.ShouldNotContain(Permissions.Performance.Run);
        SupportAccess.Granted.ShouldNotContain(Permissions.Roles.Write);
        SupportAccess.Granted.ShouldNotContain(Permissions.Staff.Write);
        SupportAccess.Granted.ShouldNotContain(Permissions.Pos.Access);
    }

    [Fact]
    public void Every_platform_support_permission_has_what_it_requires()
    {
        foreach (var key in SupportAccess.Granted)
        {
            PermissionCatalogue.Get(key).Requires.ShouldAllBe(required => SupportAccess.Granted.Contains(required));
        }
    }

    [Fact]
    public void No_system_role_is_named_platform_support()
    {
        SystemRoles.All.ShouldNotContain(role => role.Name == SupportAccess.RoleName);
    }
}
