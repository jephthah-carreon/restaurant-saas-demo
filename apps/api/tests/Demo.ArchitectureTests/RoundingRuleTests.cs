using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using ArchAssembly = System.Reflection.Assembly;

namespace Demo.ArchitectureTests;

/// <summary>
/// D9.2 (3): amounts are rounded in one place, <c>Money</c>, because .NET rounds halves to even unless told otherwise.
/// The rule can't tell an amount from another decimal, so it covers every <c>Math.Round</c> and
/// <c>decimal.Round</c>, every other way to drop a decimal's fraction, and turning one into a whole number.
/// </summary>
public sealed class RoundingRuleTests
{
    private const string Money = "Demo.Platform.Monetary.Money";

    private static readonly string[] _dropsTheFraction = ["Floor(", "Ceiling(", "Truncate(", "ToInt", "op_Explicit("];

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
            .Select(call => $"{call.TargetMember.DeclaringType.Name}.{call.TargetMember.Name[..call.TargetMember.Name.IndexOf('(', StringComparison.Ordinal)]}")
            .Distinct()
            .ShouldBe(
                ["Math.Round", "Decimal.Round", "Convert.ToInt64", "Math.Floor", "Decimal.Ceiling", "Decimal.Truncate", "Decimal.op_Explicit", "Decimal.ToInt64"],
                ignoreOrder: true);
    }

    private static List<string> Rounders(Architecture architecture) => [.. architecture.Types
        .Where(type => type.Dependencies.OfType<MethodCallDependency>().Any(IsRounding))
        .Select(type => type.FullName)
        .Distinct()];

    private static bool IsRounding(MethodCallDependency call) =>
        call.TargetMember.DeclaringType.FullName switch
        {
            "System.Math" or "System.Decimal" when call.TargetMember.Name.StartsWith("Round(", StringComparison.Ordinal) => true,
            "System.Math" or "System.Decimal" or "System.Convert" => call.TargetMember.Name.EndsWith("(System.Decimal)", StringComparison.Ordinal)
                && _dropsTheFraction.Any(name => call.TargetMember.Name.StartsWith(name, StringComparison.Ordinal)),
            _ => false,
        };

    private static bool IsOrIsInside(string typeName, string outer) =>
        typeName == outer || typeName.StartsWith(outer + "+", StringComparison.Ordinal);

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
