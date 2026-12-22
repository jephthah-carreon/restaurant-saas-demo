namespace Demo.ArchitectureTests.Fixtures;

/// <summary>Rounding outside <c>Money</c>, for the rounding rule to find.</summary>
internal static class RoundingBypasses
{
    public static decimal BankersRounding(decimal amount) => Math.Round(amount, 2);

    public static Func<decimal, decimal> InALambda() => amount => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static long ConvertedToCents(decimal amount) => Convert.ToInt64(amount * 100);
}
