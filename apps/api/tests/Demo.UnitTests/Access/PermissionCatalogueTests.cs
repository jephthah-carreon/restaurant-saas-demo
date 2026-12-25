using System.Reflection;
using Demo.Platform.Access;

namespace Demo.UnitTests.Access;

public sealed class PermissionCatalogueTests
{
    private static readonly string[] _backOfficeKeys =
    [
        "orders.read", "orders.manage", "orders.discount", "orders.refund",
        "menus.read", "menus.write",
        "stores.read", "stores.write", "stores.hours.write", "stores.tables.write",
        "devices.manage", "discounts.manage", "reports.read",
        "staff.read", "staff.write", "roles.write",
        "settings.read", "settings.write", "payments.settings.write",
        "audit.read", "performance.run", "customers.read", "customers.erase",
    ];

    private static readonly string[] _reservedPosKeys =
    [
        "pos.access", "pos.approve", "orders.void", "orders.comp", "orders.others.read", "orders.others.write",
        "orders.transfer", "orders.refund.unlinked", "payments.take", "payments.offline", "discounts.custom",
        "cashdrawer.open", "cashdrawer.manage", "timeclock.manage", "day.close", "taxes.exempt", "giftcards.adjust",
        "staff.pins.manage",
    ];

    [Fact]
    public void Holds_exactly_the_back_office_keys_and_the_reserved_pos_keys()
    {
        PermissionCatalogue.All.Select(permission => permission.Key)
            .ShouldBe(_backOfficeKeys.Concat(_reservedPosKeys), ignoreOrder: true);
    }

    [Fact]
    public void Keys_are_unique_and_use_area_dot_action()
    {
        var keys = PermissionCatalogue.All.Select(permission => permission.Key).ToList();

        keys.Distinct(StringComparer.Ordinal).Count().ShouldBe(keys.Count);
        keys.ShouldAllBe(key => System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z]+(\\.[a-z]+){1,2}$"));
    }

    [Fact]
    public void Reserved_pos_keys_are_on_the_pos_surface_and_no_other_key_is()
    {
        PermissionCatalogue.All.Where(permission => permission.Surface == PermissionSurface.Pos)
            .Select(permission => permission.Key)
            .ShouldBe(_reservedPosKeys, ignoreOrder: true);
    }

    [Fact]
    public void Exactly_the_flagged_keys_are_sensitive()
    {
        PermissionCatalogue.All.Where(permission => permission.IsSensitive)
            .Select(permission => permission.Key)
            .ShouldBe(["orders.refund", "payments.settings.write", "audit.read", "performance.run", "customers.erase"], ignoreOrder: true);
    }

    [Fact]
    public void A_refund_requires_reading_orders()
    {
        PermissionCatalogue.Get(Permissions.Orders.Refund).Requires.ShouldContain(Permissions.Orders.Read);
    }

    [Fact]
    public void Every_required_key_is_in_the_catalogue_and_never_the_key_itself()
    {
        foreach (var permission in PermissionCatalogue.All)
        {
            permission.Requires.ShouldNotContain(permission.Key);
            permission.Requires.ShouldAllBe(required => PermissionCatalogue.Contains(required));
        }
    }

    [Fact]
    public void A_back_office_key_never_requires_a_pos_only_key()
    {
        foreach (var permission in PermissionCatalogue.All.Where(permission => permission.Surface != PermissionSurface.Pos))
        {
            permission.Requires.ShouldAllBe(required => PermissionCatalogue.Get(required).Surface != PermissionSurface.Pos);
        }
    }

    [Fact]
    public void Requirements_have_no_cycles()
    {
        foreach (var permission in PermissionCatalogue.All)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(permission.Requires);
            while (pending.TryPop(out var key))
            {
                key.ShouldNotBe(permission.Key);
                if (seen.Add(key))
                {
                    foreach (var next in PermissionCatalogue.Get(key).Requires)
                    {
                        pending.Push(next);
                    }
                }
            }
        }
    }

    [Fact]
    public void Every_typed_constant_is_a_catalogue_key_and_every_key_has_one()
    {
        var constants = NestedTypes(typeof(Permissions))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        constants.ShouldBe(PermissionCatalogue.All.Select(permission => permission.Key), ignoreOrder: true);
    }

    [Fact]
    public void Every_key_fits_the_role_permission_column()
    {
        PermissionCatalogue.All.ShouldAllBe(permission => permission.Key.Length <= 64);
    }

    [Fact]
    public void Callers_cannot_change_the_catalogue()
    {
        PermissionCatalogue.All.ShouldNotBeAssignableTo<PermissionDefinition[]>();
        PermissionCatalogue.All.ShouldAllBe(permission => !(permission.Requires is string[]));
    }

    [Fact]
    public void Two_definitions_with_the_same_contents_are_equal()
    {
        var refund = PermissionCatalogue.Get(Permissions.Orders.Refund);
        var copy = new PermissionDefinition(refund.Key, refund.Surface, refund.IsSensitive, [.. refund.Requires]);

        copy.ShouldBe(refund);
        copy.GetHashCode().ShouldBe(refund.GetHashCode());
        (copy with { Requires = [] }).ShouldNotBe(refund);
    }

    [Theory]
    [InlineData("orders.unknown")]
    [InlineData("")]
    [InlineData("ORDERS.READ")]
    public void An_unknown_key_is_not_in_the_catalogue(string key)
    {
        PermissionCatalogue.Contains(key).ShouldBeFalse();
        PermissionCatalogue.TryGet(key, out _).ShouldBeFalse();
        Should.Throw<KeyNotFoundException>(() => PermissionCatalogue.Get(key));
    }

    private static IEnumerable<Type> NestedTypes(Type type) =>
        type.GetNestedTypes().SelectMany(nested => NestedTypes(nested).Prepend(nested));
}
