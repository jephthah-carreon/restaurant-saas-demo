namespace Demo.Platform.Ordering;

/// <summary>Where an order comes from (D25.2). A table QR code is <see cref="Web"/> with a table number.</summary>
public enum OrderSource
{
    Web,
    Pos,
    Kiosk,

    /// <summary>Reserved for a mobile app; nothing makes these orders.</summary>
    App,

    /// <summary>Reserved for delivery marketplaces; nothing makes these orders.</summary>
    Marketplace,
}
