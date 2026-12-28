using System.Security.Cryptography;
using System.Text;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Ordering;

/// <summary>
/// Someone who ordered from a restaurant, matched by email at checkout (D9.5). Not an account: there is nothing to sign in
/// to. Emptying the personal columns, with <see cref="ErasedAtUtc"/> set, leaves the row for its orders to point at.
/// </summary>
public sealed class Customer : IHasStandardColumns, ITenantOwned
{
    public const int MaxNameLength = 100;

    public const int MaxEmailLength = 256;

    public const int MaxPhoneLength = 30;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    [PersonalData]
    public string? Name { get; set; }

    [PersonalData]
    public string? Email { get; set; }

    /// <summary>
    /// What customers are matched by, from <see cref="HashOf"/>. The unique index is on this and not on the email, because
    /// SQL Server puts a duplicate key's value in its error message, and error messages reach the logs.
    /// </summary>
    [PersonalData]
    public byte[]? EmailHash { get; set; }

    [PersonalData]
    public string? Phone { get; set; }

    /// <summary>Whether they agreed to marketing. Off until they say so.</summary>
    public bool MarketingConsent { get; set; }

    /// <summary>The first order they paid for. Until there is one it is the first they tried, and isn't shown.</summary>
    public required DateTime FirstOrderAtUtc { get; set; }

    public required DateTime LastOrderAtUtc { get; set; }

    public int OrderCount { get; set; } = 1;

    public DateTime? ErasedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Counts an order they paid for. The details on their latest one are the ones to keep.</summary>
    public void Ordered(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (OrderCount == 0 || order.PlacedAtUtc < FirstOrderAtUtc)
        {
            FirstOrderAtUtc = order.PlacedAtUtc;
        }

        OrderCount++;
        if (order.PlacedAtUtc < LastOrderAtUtc)
        {
            return;
        }

        LastOrderAtUtc = order.PlacedAtUtc;
        if (ErasedAtUtc is null)
        {
            (Name, Phone) = (order.CustomerName, order.CustomerPhone);
        }
    }

    /// <summary>Empties who they are. The row stays for its orders, and the same person ordering again is a new customer.</summary>
    public void Erase(DateTime utc)
    {
        (Name, Email, EmailHash, Phone) = (null, null, null, null);
        MarketingConsent = false;
        ErasedAtUtc = utc;
    }

    /// <summary>The same for an email however its letters are cased or spaced around.</summary>
    public static byte[] HashOf(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToUpperInvariant()));
    }
}
