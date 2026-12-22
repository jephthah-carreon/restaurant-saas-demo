namespace Demo.Platform.Tenancy;

/// <summary>Where a moment falls in a store's trading: the day its sales count towards, and the hour on its clock (D12.1).</summary>
/// <param name="BusinessDate">The trading day, which runs from one closeout to the next.</param>
/// <param name="LocalHour">The hour on the store's clock, 0 to 23.</param>
public readonly record struct TradingDay(DateOnly BusinessDate, int LocalHour);

/// <summary>A closeout hour that is saved but doesn't apply yet.</summary>
/// <param name="CurrentHour">The hour that ends today's trading.</param>
/// <param name="AppliesOn">The first trading day that ends at the new hour.</param>
public sealed record CloseoutChange(int CurrentHour, DateOnly AppliesOn);
