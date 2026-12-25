using Demo.Platform.Monetary;
using Demo.Platform.Ordering;

namespace Demo.Api.Customers;

/// <summary>Which customers to list.</summary>
public sealed record CustomerSearchRequest
{
    /// <summary>A part of the name or the email address, or at least 4 digits of the phone number. Everyone when left out.</summary>
    public string? Search { get; init; }

    /// <summary>The nextCursor of the page before, for the page after it.</summary>
    public string? Cursor { get; init; }

    /// <summary>Customers a page, 1 to 200; 50 when left out.</summary>
    public int? Limit { get; init; }
}

/// <summary>One page of the restaurant's customers, those who ordered last first.</summary>
/// <param name="Customers">The customers.</param>
/// <param name="NextCursor">Pass as <c>cursor</c> for the next page; null on the last page.</param>
public sealed record CustomerPageResponse(IReadOnlyList<CustomerResponse> Customers, string? NextCursor);

/// <summary>Someone who ordered from the restaurant.</summary>
/// <param name="Id">The customer.</param>
/// <param name="Name">Their name on their latest order; null when it was erased.</param>
/// <param name="Email">Their email address; null when it was erased.</param>
/// <param name="Phone">Their phone number; null when it was erased.</param>
/// <param name="MarketingConsent">Whether they agreed to marketing.</param>
/// <param name="IsErased">Whether their details were erased.</param>
/// <param name="OrderCount">The orders they paid for, in all of the restaurant's stores.</param>
/// <param name="FirstOrderAt">When they first ordered; null when they never paid.</param>
/// <param name="LastOrderAt">When they last ordered; null when they never paid.</param>
public sealed record CustomerResponse(
    Guid Id,
    string? Name,
    string? Email,
    string? Phone,
    bool MarketingConsent,
    bool IsErased,
    int OrderCount,
    DateTimeOffset? FirstOrderAt,
    DateTimeOffset? LastOrderAt)
{
    /// <summary>Why nobody can erase their details here, to show in place of the button; null when that is possible, and in a list.</summary>
    public string? EraseRefusal { get; init; }
}

/// <summary>One page of a customer's orders, the latest first.</summary>
/// <param name="Orders">The orders in the stores you work in.</param>
/// <param name="NextCursor">Pass as <c>cursor</c> for the next page; null on the last page.</param>
public sealed record CustomerOrderPageResponse(IReadOnlyList<CustomerOrderResponse> Orders, string? NextCursor);

/// <summary>An order of a customer.</summary>
/// <param name="Id">The order.</param>
/// <param name="StoreId">The store it is from.</param>
/// <param name="StoreName">The store's name.</param>
/// <param name="Number">What people call it by; it starts again at 1 every trading day.</param>
/// <param name="BusinessDate">The trading day it counts towards.</param>
/// <param name="PlacedAt">When it was placed.</param>
/// <param name="Type">How the customer gets it.</param>
/// <param name="Status">Where it is.</param>
/// <param name="PaymentStatus">What has been paid, or given back.</param>
/// <param name="Total">What the customer pays.</param>
public sealed record CustomerOrderResponse(
    Guid Id,
    Guid StoreId,
    string StoreName,
    int Number,
    DateOnly BusinessDate,
    DateTimeOffset PlacedAt,
    OrderType Type,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    Money Total);
