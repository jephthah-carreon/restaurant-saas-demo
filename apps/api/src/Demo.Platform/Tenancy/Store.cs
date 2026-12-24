using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>One of a tenant's restaurant locations, reached at <c>/{slug}</c> on the tenant's host name.</summary>
public sealed class Store : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int DefaultCloseoutHour = 4;

    /// <summary>The latest closeout hour. Later than this, a day's lunch would count towards the day before.</summary>
    public const int MaxCloseoutHour = 11;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The path segment, unique within the tenant.</summary>
    public required string Slug { get; set; }

    public required string Name { get; set; }

    /// <summary>The IANA time zone id, such as <c>America/New_York</c>. Change it with <see cref="SetTradingDay"/>.</summary>
    public required string TimeZone { get; set; }

    /// <summary>The tax rules the store sells under; it starts as the tenant's market.</summary>
    public required Market TaxMarket { get; set; }

    /// <summary>The local hour at which the store's business day ends and closeout runs. Change it with <see cref="SetTradingDay"/>.</summary>
    public int CloseoutHour { get; set; } = DefaultCloseoutHour;

    /// <summary>The time zone that trading days before <see cref="TradingDayChangesOn"/> use.</summary>
    public string? PreviousTimeZone { get; private set; }

    /// <summary>The closeout hour that ends the trading days before <see cref="TradingDayChangesOn"/>.</summary>
    public int? PreviousCloseoutHour { get; private set; }

    /// <summary>The first trading day under the current time zone and closeout hour; <see langword="null"/> when they never changed.</summary>
    public DateOnly? TradingDayChangesOn { get; private set; }

    public StoreStatus Status { get; set; } = StoreStatus.Active;

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// The trading day of a sale at <paramref name="utc"/>, which is now or later than the last change to the trading day:
    /// a sale keeps the day it was given, so the rules before that aren't kept.
    /// </summary>
    public TradingDay TradingDayAt(DateTime utc)
    {
        if (TradingDayChangesOn is not { } changesOn)
        {
            return Rule(TimeZone, CloseoutHour, utc);
        }

        // No day comes twice or before one that already had sales, however far the clock or the hour moved.
        var before = Rule(PreviousTimeZone!, PreviousCloseoutHour!.Value, utc);
        if (before.BusinessDate < changesOn)
        {
            return before with { BusinessDate = changesOn.AddDays(-1) };
        }

        var after = Rule(TimeZone, CloseoutHour, utc);
        return after.BusinessDate < changesOn ? after with { BusinessDate = changesOn } : after;
    }

    /// <summary>Changes what makes a trading day, from the next one on (D12.1).</summary>
    public void SetTradingDay(string timeZone, int closeoutHour, DateTime nowUtc)
    {
        if (timeZone == TimeZone && closeoutHour == CloseoutHour)
        {
            return;
        }

        var today = TradingDayAt(nowUtc).BusinessDate;
        if (TradingDayChangesOn is not { } changesOn || changesOn <= today)
        {
            PreviousTimeZone = TimeZone;
            PreviousCloseoutHour = CloseoutHour;
            TradingDayChangesOn = today.AddDays(1);
        }

        TimeZone = timeZone;
        CloseoutHour = closeoutHour;
    }

    /// <summary>The closeout hour still in force at <paramref name="nowUtc"/> when a new one is waiting for its first day.</summary>
    public CloseoutChange? CloseoutChangeAt(DateTime nowUtc) =>
        TradingDayChangesOn is { } changesOn && PreviousCloseoutHour is { } previous && previous != CloseoutHour
            && TradingDayAt(nowUtc).BusinessDate < changesOn
                ? new CloseoutChange(previous, changesOn)
                : null;

    /// <summary>The hour the trading day of <paramref name="businessDate"/> begins; a new closeout hour first ends that day.</summary>
    public int TradingDayStartsAt(DateOnly businessDate) =>
        TradingDayChangesOn is { } changesOn && businessDate <= changesOn ? PreviousCloseoutHour!.Value : CloseoutHour;

    /// <summary>The date on the store's calendar, which tax rates and surcharges go by.</summary>
    public DateOnly DateAt(DateTime utc) => DateOnly.FromDateTime(LocalTime(TimeZone, utc));

    private static DateTime LocalTime(string timeZone, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(timeZone));

    private static TradingDay Rule(string timeZone, int closeoutHour, DateTime utc)
    {
        var local = LocalTime(timeZone, utc);
        var date = DateOnly.FromDateTime(local);
        return new TradingDay(local.Hour < closeoutHour ? date.AddDays(-1) : date, local.Hour);
    }
}
