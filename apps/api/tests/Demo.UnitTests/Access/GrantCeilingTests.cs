using Demo.Platform.Access;

namespace Demo.UnitTests.Access;

public sealed class GrantCeilingTests
{
    private static readonly Guid _chicago = Guid.NewGuid();
    private static readonly Guid _austin = Guid.NewGuid();
    private static readonly Guid _self = Guid.NewGuid();
    private static readonly Guid _other = Guid.NewGuid();

    private static Grantor Manager(StoreScope stores) => new(_self, SystemRoles.Manager.Permissions, stores);

    private static Grantor Owner() => new(_self, SystemRoles.Owner.Permissions, StoreScope.All);

    [Fact]
    public void A_role_may_hold_permissions_the_editor_holds()
    {
        GrantCeiling.CheckRoleEdit(Manager(StoreScope.All), [], ["menus.read", "orders.read", "orders.refund"]).ShouldBe(GrantCheck.Allowed);
    }

    [Fact]
    public void A_role_may_not_hold_a_permission_the_editor_lacks_and_the_check_names_it()
    {
        var check = GrantCeiling.CheckRoleEdit(Manager(StoreScope.All), [], ["menus.read", "audit.read", "roles.write", "staff.read"]);

        check.Outcome.ShouldBe(GrantOutcome.ExceedsPermissions);
        check.Missing.ShouldBe(["audit.read", "roles.write"], ignoreOrder: true);
    }

    [Fact]
    public void Editing_a_role_needs_all_store_scope()
    {
        GrantCeiling.CheckRoleEdit(Manager(StoreScope.Only(_chicago)), [], ["menus.read"]).Outcome.ShouldBe(GrantOutcome.NeedsAllStores);
    }

    [Fact]
    public void A_role_may_not_hold_an_unknown_key()
    {
        var check = GrantCeiling.CheckRoleEdit(Owner(), [], ["menus.read", "menus.retired"]);

        check.Outcome.ShouldBe(GrantOutcome.UnknownPermission);
        check.Missing.ShouldBe(["menus.retired"]);
    }

    [Fact]
    public void A_role_may_not_hold_a_reserved_pos_key_even_for_the_owner()
    {
        var check = GrantCeiling.CheckRoleEdit(Owner(), [], ["pos.access"]);

        check.Outcome.ShouldBe(GrantOutcome.ReservedPermission);
        check.Missing.ShouldBe(["pos.access"]);
    }

    [Fact]
    public void A_role_must_hold_the_keys_its_permissions_require()
    {
        var check = GrantCeiling.CheckRoleEdit(Owner(), [], ["orders.refund"]);

        check.Outcome.ShouldBe(GrantOutcome.MissingRequirement);
        check.Missing.ShouldBe(["orders.read"]);
    }

    [Fact]
    public void A_manager_assigns_a_role_within_their_permissions_and_stores()
    {
        GrantCeiling.CheckAssign(Manager(StoreScope.Only(_chicago, _austin)), _other, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago))
            .ShouldBe(GrantCheck.Allowed);
    }

    [Fact]
    public void Assigning_a_role_with_a_permission_the_grantor_lacks_is_refused()
    {
        var check = GrantCeiling.CheckAssign(Manager(StoreScope.All), _other, SystemRoles.Owner.Permissions, StoreScope.All);

        check.Outcome.ShouldBe(GrantOutcome.ExceedsPermissions);
        check.Missing.ShouldContain("roles.write");
    }

    [Fact]
    public void Assigning_stores_outside_the_grantors_stores_is_refused()
    {
        GrantCeiling.CheckAssign(Manager(StoreScope.Only(_chicago)), _other, SystemRoles.Reports.Permissions, StoreScope.Only(_austin))
            .Outcome.ShouldBe(GrantOutcome.ExceedsStores);
    }

    [Fact]
    public void A_single_store_grantor_cannot_give_all_store_scope()
    {
        GrantCeiling.CheckAssign(Manager(StoreScope.Only(_chicago)), _other, SystemRoles.Reports.Permissions, StoreScope.All)
            .Outcome.ShouldBe(GrantOutcome.ExceedsStores);
    }

    [Fact]
    public void Nobody_changes_their_own_role_or_stores_not_even_the_owner()
    {
        GrantCeiling.CheckAssign(Owner(), _self, SystemRoles.Reports.Permissions, StoreScope.All).Outcome.ShouldBe(GrantOutcome.SelfChange);
        GrantCeiling.CheckEditMember(Owner(), _self, SystemRoles.Owner.Permissions, StoreScope.All).Outcome.ShouldBe(GrantOutcome.SelfChange);
    }

    [Fact]
    public void A_member_whose_role_exceeds_the_editor_is_out_of_reach()
    {
        var check = GrantCeiling.CheckEditMember(Manager(StoreScope.All), _other, SystemRoles.Owner.Permissions, StoreScope.All);

        check.Outcome.ShouldBe(GrantOutcome.ExceedsPermissions);
    }

    [Fact]
    public void A_member_with_a_store_outside_the_editors_stores_is_out_of_reach()
    {
        GrantCeiling.CheckEditMember(
                Manager(StoreScope.Only(_chicago)), _other, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago, _austin))
            .Outcome.ShouldBe(GrantOutcome.ExceedsStores);
    }

    [Fact]
    public void A_member_within_the_editors_permissions_and_stores_can_be_edited()
    {
        GrantCeiling.CheckEditMember(Manager(StoreScope.Only(_chicago)), _other, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago))
            .ShouldBe(GrantCheck.Allowed);
    }

    [Fact]
    public void Editing_a_role_needs_the_editor_to_hold_its_current_permissions_too()
    {
        var check = GrantCeiling.CheckRoleEdit(
            Manager(StoreScope.All), ["settings.read", "payments.settings.write"], ["settings.read"]);

        check.Outcome.ShouldBe(GrantOutcome.ExceedsPermissions);
        check.Missing.ShouldBe(["payments.settings.write"]);
    }

    [Fact]
    public void A_current_key_the_catalogue_no_longer_has_does_not_block_an_edit()
    {
        GrantCeiling.CheckRoleEdit(Manager(StoreScope.All), ["menus.read", "menus.retired"], ["menus.read"])
            .ShouldBe(GrantCheck.Allowed);
    }

    [Fact]
    public void Reassigning_needs_reach_over_the_member_as_they_are_and_as_they_would_be()
    {
        var manager = Manager(StoreScope.Only(_chicago));

        GrantCeiling.CheckReassign(manager, _other, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago),
                SystemRoles.Reports.Permissions, StoreScope.Only(_chicago))
            .ShouldBe(GrantCheck.Allowed);
        GrantCeiling.CheckReassign(manager, _other, SystemRoles.Owner.Permissions, StoreScope.Only(_chicago),
                SystemRoles.Reports.Permissions, StoreScope.Only(_chicago))
            .Outcome.ShouldBe(GrantOutcome.ExceedsPermissions);
        GrantCeiling.CheckReassign(manager, _other, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago),
                SystemRoles.Reports.Permissions, StoreScope.Only(_austin))
            .Outcome.ShouldBe(GrantOutcome.ExceedsStores);
        GrantCeiling.CheckReassign(manager, _self, SystemRoles.Reports.Permissions, StoreScope.Only(_chicago),
                SystemRoles.Reports.Permissions, StoreScope.Only(_chicago))
            .Outcome.ShouldBe(GrantOutcome.SelfChange);
    }

    [Fact]
    public void A_store_list_names_at_least_one_store()
    {
        Should.Throw<ArgumentException>(() => StoreScope.Only());
    }

    [Fact]
    public void All_store_scope_covers_any_list_and_a_list_covers_only_its_subsets()
    {
        StoreScope.All.Covers(StoreScope.Only(_chicago)).ShouldBeTrue();
        StoreScope.All.Covers(StoreScope.All).ShouldBeTrue();
        StoreScope.Only(_chicago, _austin).Covers(StoreScope.Only(_austin)).ShouldBeTrue();
        StoreScope.Only(_chicago).Covers(StoreScope.Only(_chicago, _austin)).ShouldBeFalse();
        StoreScope.Only(_chicago).Covers(StoreScope.All).ShouldBeFalse();
    }
}
