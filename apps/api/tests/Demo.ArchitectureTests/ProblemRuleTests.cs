using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using ArchAssembly = System.Reflection.Assembly;

namespace Demo.ArchitectureTests;

/// <summary>
/// D5.8: problems carry codes from the error catalogue. Endpoints and middleware write them through <c>ApiProblems</c>,
/// which takes only a catalogued error, so a problem with a made-up code can't be written; the framework's own
/// problems get a general code when they are written.
/// </summary>
public sealed class ProblemRuleTests
{
    /// <summary>ApiProblems, and the exception handler that writes the catalogued malformed-JSON problem itself.</summary>
    private static readonly string[] _allowed = ["Demo.Api.Errors.ApiProblems", "Demo.Api.Middleware.MalformedJsonExceptionHandler"];

    private static readonly Architecture _architecture = new ArchLoader()
        .LoadAssemblies(Load("Demo.Api"), Load("Demo.Features"), Load("Demo.Platform"), Load("Demo.Integrations"))
        .Build();

    private static readonly Architecture _fixtures = new ArchLoader()
        .LoadAssemblies(typeof(ProblemRuleTests).Assembly)
        .Build();

    [Fact]
    public void Problems_are_written_only_through_the_catalogue()
    {
        ProblemWriters(_architecture).Where(type => !_allowed.Any(allowed => IsOrIsInside(type, allowed))).ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_sees_typed_results_and_results_even_in_lambdas()
    {
        ProblemWriters(_fixtures).Where(type => IsOrIsInside(type, "Demo.ArchitectureTests.Fixtures.ProblemBypasses"))
            .ShouldNotBeEmpty();
        _fixtures.Types.Where(type => IsOrIsInside(type.FullName, "Demo.ArchitectureTests.Fixtures.ProblemBypasses"))
            .SelectMany(type => type.Dependencies.OfType<MethodCallDependency>())
            .Where(IsProblemCall)
            .Select(call => call.TargetMember.DeclaringType.FullName)
            .Distinct()
            .ShouldBe(
                ["Microsoft.AspNetCore.Http.TypedResults", "Microsoft.AspNetCore.Http.Results", "Microsoft.AspNetCore.Mvc.ProblemDetails"],
                ignoreOrder: true);
    }

    private static List<string> ProblemWriters(Architecture architecture) => [.. architecture.Types
        .Where(type => type.Dependencies.OfType<MethodCallDependency>().Any(IsProblemCall))
        .Select(type => type.FullName)
        .Distinct()];

    private static bool IsProblemCall(MethodCallDependency call) => call.TargetMember.DeclaringType.FullName switch
    {
        "Microsoft.AspNetCore.Http.TypedResults" or "Microsoft.AspNetCore.Http.Results" =>
            call.TargetMember.Name.StartsWith("Problem(", StringComparison.Ordinal)
            || call.TargetMember.Name.StartsWith("ValidationProblem(", StringComparison.Ordinal),
        "Microsoft.AspNetCore.Mvc.ProblemDetails" or "Microsoft.AspNetCore.Http.HttpValidationProblemDetails" =>
            call.TargetMember.Name.StartsWith(".ctor", StringComparison.Ordinal),
        _ => false,
    };

    private static bool IsOrIsInside(string typeName, string outer) =>
        typeName == outer || typeName.StartsWith(outer + "+", StringComparison.Ordinal);

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
