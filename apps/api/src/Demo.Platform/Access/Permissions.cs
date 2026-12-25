namespace Demo.Platform.Access;

/// <summary>
/// The permission keys as typed constants (D8.3 (1)), so endpoints and role sets can't misspell one. Every constant
/// here is a key in <see cref="PermissionCatalogue"/>.
/// </summary>
public static class Permissions
{
    public static class Orders
    {
        public const string Read = "orders.read";
        public const string Manage = "orders.manage";
        public const string Discount = "orders.discount";
        public const string Refund = "orders.refund";
        public const string Void = "orders.void";
        public const string Comp = "orders.comp";
        public const string OthersRead = "orders.others.read";
        public const string OthersWrite = "orders.others.write";
        public const string Transfer = "orders.transfer";
        public const string RefundUnlinked = "orders.refund.unlinked";
    }

    public static class Menus
    {
        public const string Read = "menus.read";
        public const string Write = "menus.write";
    }

    public static class Stores
    {
        public const string Read = "stores.read";
        public const string Write = "stores.write";
        public const string HoursWrite = "stores.hours.write";
        public const string TablesWrite = "stores.tables.write";
    }

    public static class Devices
    {
        public const string Manage = "devices.manage";
    }

    public static class Discounts
    {
        public const string Manage = "discounts.manage";
        public const string Custom = "discounts.custom";
    }

    public static class Reports
    {
        public const string Read = "reports.read";
    }

    public static class Staff
    {
        public const string Read = "staff.read";
        public const string Write = "staff.write";
        public const string PinsManage = "staff.pins.manage";
    }

    public static class Roles
    {
        public const string Write = "roles.write";
    }

    public static class Settings
    {
        public const string Read = "settings.read";
        public const string Write = "settings.write";
    }

    public static class Payments
    {
        public const string SettingsWrite = "payments.settings.write";
        public const string Take = "payments.take";
        public const string Offline = "payments.offline";
    }

    public static class Audit
    {
        public const string Read = "audit.read";
    }

    public static class Performance
    {
        public const string Run = "performance.run";
    }

    public static class Customers
    {
        public const string Read = "customers.read";
        public const string Erase = "customers.erase";
    }

    public static class Pos
    {
        public const string Access = "pos.access";
        public const string Approve = "pos.approve";
    }

    public static class CashDrawer
    {
        public const string Open = "cashdrawer.open";
        public const string Manage = "cashdrawer.manage";
    }

    public static class TimeClock
    {
        public const string Manage = "timeclock.manage";
    }

    public static class Day
    {
        public const string Close = "day.close";
    }

    public static class Taxes
    {
        public const string Exempt = "taxes.exempt";
    }

    public static class GiftCards
    {
        public const string Adjust = "giftcards.adjust";
    }
}
