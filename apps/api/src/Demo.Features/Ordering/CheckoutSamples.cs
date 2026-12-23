using System.Security.Cryptography;
using Demo.Platform.Tenancy;

namespace Demo.Features.Ordering;

/// <summary>A made-up customer.</summary>
public sealed record CheckoutSample(CheckoutContact Contact, DeliveryAddress Address);

/// <summary>
/// What customers of the demo's shared restaurants order with (D21.1 (1)). Every visitor sees those orders on the same
/// board, so names, addresses and notes are picked from here and never typed.
/// </summary>
public static class CheckoutSamples
{
    // The phone numbers are the ranges kept for fiction: 555-0100 to 0199, and the ACMA's mobile numbers.
    private static readonly CheckoutSample[] _us =
    [
        Us("Maya Collins", "(312) 555-0101", "120 Sample Street", "Apt 4"),
        Us("Leo Navarro", "(312) 555-0112", "48 Example Avenue"),
        Us("Grace Okafor", "(312) 555-0123", "905 Placeholder Road", "Floor 2"),
        Us("Owen Fischer", "(312) 555-0134", "7 Demo Lane"),
        Us("Priya Raman", "(312) 555-0145", "331 Sample Street"),
        Us("Hugo Lindqvist", "(312) 555-0156", "64 Test Court", "Unit 9"),
        Us("Nora Abadi", "(312) 555-0167", "210 Example Avenue"),
        Us("Theo Marchetti", "(312) 555-0178", "18 Placeholder Road"),
    ];

    private static readonly CheckoutSample[] _au =
    [
        Au("Isla Bennett", "0491 570 006", "12 Sample Street", "Unit 3"),
        Au("Kai Nakamura", "0491 570 156", "85 Example Parade"),
        Au("Zoe Papadakis", "0491 570 157", "4 Placeholder Lane"),
        Au("Finn Gallagher", "0491 570 158", "230 Demo Road", "Level 1"),
        Au("Amira Haddad", "0491 570 159", "57 Test Crescent"),
        Au("Jack Whitlam", "0491 570 110", "9 Example Parade"),
    ];

    /// <summary>The notes a customer can add.</summary>
    public static IReadOnlyList<string> Instructions { get; } =
        ["No onions, please", "Sauce on the side", "Extra napkins", "Please pack the hot and cold food apart", "Leave it at the door", "Ring the bell"];

    /// <summary>One of the market's made-up customers.</summary>
    public static CheckoutSample Any(Market market) => RandomNumberGenerator.GetItems<CheckoutSample>(For(market), 1)[0];

    /// <summary>Whether everything in the request is from here: one customer's own details and one of the notes.</summary>
    public static bool Holds(Market market, CheckoutContact contact, DeliveryAddress? address, string? instructions) =>
        For(market).Any(sample => sample.Contact == contact && (address is null || sample.Address == address))
        && (instructions is null || Instructions.Contains(instructions));

    private static CheckoutSample[] For(Market market) => market == Market.AU ? _au : _us;

    private static CheckoutSample Us(string name, string phone, string line1, string? line2 = null) =>
        new(ContactOf(name, phone), new(line1, line2, "Chicago", "IL", "60601"));

    private static CheckoutSample Au(string name, string phone, string line1, string? line2 = null) =>
        new(ContactOf(name, phone), new(line1, line2, "Sydney", "NSW", "2000"));

    private static CheckoutContact ContactOf(string name, string phone) =>
        new(name, $"{name.Replace(' ', '.').ToLowerInvariant()}@example.test", phone);
}
