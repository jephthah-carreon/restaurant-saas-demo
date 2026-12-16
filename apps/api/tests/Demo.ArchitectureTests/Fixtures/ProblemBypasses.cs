using Microsoft.AspNetCore.Http;

namespace Demo.ArchitectureTests.Fixtures;

/// <summary>Problems written without the error catalogue, for the problem rule to find.</summary>
internal static class ProblemBypasses
{
    public static IResult Typed() => TypedResults.Problem(statusCode: 418, extensions: new Dictionary<string, object?> { ["code"] = "tea.pot" });

    public static Func<IResult> InALambda() => () => Results.Problem(statusCode: 418);
}
