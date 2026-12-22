using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using ArchAssembly = System.Reflection.Assembly;

namespace Demo.ArchitectureTests;

/// <summary>
/// D9.2 (3): amounts are rounded in one place, <c>Money</c>, because .NET rounds halves to even unless told otherwise.
/// The rule can't tell an amount from another decimal, so it covers every <c>Math.Round</c> and
/// <c>decimal.Round</c>, and turning a decimal into a whole number with <c>Convert</c>.
/// </summary>
public sealed class RoundingRuleTests
{
    private const string Money = "Demo.Platform.Monetary.Money";

    private static readonly Architecture _architecture = new ArchLoader()
        .LoadAssemblies(
            Load("Demo.Api"), Load("Demo.Worker"), Load("Demo.Platform"), Load("Demo.Features"), Load("Demo.Data"),
            Load("Demo.Integrations"), Load("Demo.Jobs"), Load("Demo.Seed"))
        .Build();

    private static readonly Architecture _fixtures = new ArchLoader()
        .LoadAssemblies(typeof(RoundingRuleTests).Assembly)
        .Build();

    [Fact]
    public void Only_money_rounds()
    {
        var rounding = Rounders(_architecture);

        rounding.ShouldContain(type => IsOrIsInside(type, Money));
        rounding.Where(type => !IsOrIsInside(type, Money)).ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_sees_round_methods_conversions_and_lambdas()
    {
        _fixtures.Types
            .Where(type => IsOrIsInside(type.FullName, "Demo.ArchitectureTests.Fixtures.RoundingBypasses"))
            .SelectMany(type => type.Dependencies.OfType<MethodCallDependency>())
            .Where(IsRounding)
            .Select(call => call.TargetMember.DeclaringType.FullName)
            .Distinct()
            .ShouldBe(["System.Math", "System.Decimal", "System.Convert"], ignoreOrder: true);
    }

    private static List<string> Rounders(Architecture architecture) => [.. architecture.Types
        .Where(type => type.Dependencies.OfType<MethodCallDependency>().Any(IsRounding))
        .Select(type => type.FullName)
        .Distinct()];

    private static bool IsRounding(MethodCallDependency call) =>
        call.TargetMember.DeclaringType.FullName switch
        {
            "System.Math" or "System.Decimal" => call.TargetMember.Name.StartsWith("Round(", StringComparison.Ordinal),
            "System.Convert" => call.TargetMember.Name.StartsWith("ToInt", StringComparison.Ordinal)
                && call.TargetMember.Name.EndsWith("(System.Decimal)", StringComparison.Ordinal),
            _ => false,
        };

    private static bool IsOrIsInside(string typeName, string outer) =>
        typeName == outer || typeName.StartsWith(outer + "+", StringComparison.Ordinal);

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
