using Demo.Platform.Access;

namespace Demo.UnitTests.Access;

public sealed class SystemRolesTests
{
    private static IEnumerable<string> BackOfficeKeys => PermissionCatalogue.All
        .Where(permission => permission.Surface != PermissionSurface.Pos)
        .Select(permission => permission.Key);

    [Fact]
    public void The_system_roles_are_owner_manager_and_reports()
    {
        SystemRoles.All.Select(role => (role.Key, role.Name))
            .ShouldBe([(SystemRoleKeys.Owner, "Owner"), (SystemRoleKeys.Manager, "Manager"), (SystemRoleKeys.Reports, "Reports")]);
    }

    [Fact]
    public void Owner_holds_every_permission_that_is_not_a_reserved_pos_key()
    {
        SystemRoles.Owner.Permissions.ShouldBe(BackOfficeKeys, ignoreOrder: true);
    }

    [Fact]
    public void Manager_holds_its_default_set_including_devices_and_refunds()
    {
        SystemRoles.Manager.Permissions.ShouldBe(
        [
            "orders.read", "orders.manage", "orders.discount", "orders.refund", "menus.read", "menus.write", "stores.read",
            "stores.hours.write", "stores.tables.write", "devices.manage", "discounts.manage", "reports.read", "staff.read",
            "staff.write", "settings.read", "customers.read",
        ], ignoreOrder: true);
    }

    [Fact]
    public void Reports_reads_reports_menus_and_stores()
    {
        SystemRoles.Reports.Permissions.ShouldBe(["reports.read", "menus.read", "stores.read"], ignoreOrder: true);
    }

    [Fact]
    public void The_auditor_template_reads_the_audit_log_reports_and_orders()
    {
        CustomRoleTemplates.Auditor.Name.ShouldBe("Auditor");
        CustomRoleTemplates.Auditor.Permissions.ShouldBe(["audit.read", "reports.read", "orders.read"], ignoreOrder: true);
    }

    [Fact]
    public void The_analyst_reads_reports_and_runs_the_comparison_and_only_a_restaurant_that_asks_gets_the_role()
    {
        CustomRoleTemplates.Analyst.Name.ShouldBe("Analyst");
        CustomRoleTemplates.Analyst.Permissions.ShouldBe(["reports.read", "performance.run"], ignoreOrder: true);
        CustomRoleTemplates.All.ShouldNotContain(CustomRoleTemplates.Analyst);
    }

    [Fact]
    public void No_role_or_template_holds_a_reserved_pos_key()
    {
        var reserved = PermissionCatalogue.All.Where(permission => permission.Surface == PermissionSurface.Pos)
            .Select(permission => permission.Key).ToHashSet();

        SystemRoles.All.SelectMany(role => role.Permissions).Concat(CustomRoleTemplates.Auditor.Permissions)
            .ShouldAllBe(key => !reserved.Contains(key));
    }

    [Fact]
    public void Every_role_holds_the_keys_its_permissions_require()
    {
        foreach (var permissions in SystemRoles.All.Select(role => role.Permissions).Append(CustomRoleTemplates.Auditor.Permissions))
        {
            permissions.SelectMany(key => PermissionCatalogue.Get(key).Requires).ShouldAllBe(key => permissions.Contains(key));
        }
    }

    [Fact]
    public void A_system_role_takes_its_permissions_from_code_whatever_is_stored()
    {
        RolePermissions.Effective(SystemRoleKeys.Reports, ["staff.write", "audit.read"], hasPerformancePage: false)
            .ShouldBe(SystemRoles.Reports.Permissions, ignoreOrder: true);
    }

    [Fact]
    public void A_custom_role_holds_only_its_stored_keys_so_new_permissions_never_reach_it()
    {
        RolePermissions.Effective(systemKey: null, ["menus.read", "orders.read"], hasPerformancePage: false).ShouldBe(["menus.read", "orders.read"], ignoreOrder: true);
    }

    [Fact]
    public void A_custom_role_ignores_stored_keys_the_catalogue_no_longer_has_and_reserved_pos_keys()
    {
        RolePermissions.Effective(systemKey: null, ["menus.read", "menus.retired", "pos.access"], hasPerformancePage: false).ShouldBe(["menus.read"]);
    }

    [Fact]
    public void An_unknown_system_key_grants_nothing()
    {
        RolePermissions.Effective("retired-system-role", ["menus.read"], hasPerformancePage: false).ShouldBeEmpty();
    }

    [Fact]
    public void Nobody_runs_the_comparison_in_a_restaurant_without_the_performance_page()
    {
        string[] stored = ["reports.read", "performance.run"];

        RolePermissions.Effective(systemKey: null, stored, hasPerformancePage: true).ShouldBe(stored, ignoreOrder: true);
        RolePermissions.Effective(systemKey: null, stored, hasPerformancePage: false).ShouldBe(["reports.read"]);
        RolePermissions.Effective(SystemRoleKeys.Owner, [], hasPerformancePage: false).ShouldNotContain("performance.run");
    }
}
