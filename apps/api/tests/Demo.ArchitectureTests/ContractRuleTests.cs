using System.Reflection;

namespace Demo.ArchitectureTests;

public sealed class ContractRuleTests
{
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    [Fact]
    public void Api_contracts_carry_instants_as_DateTimeOffset()
    {
        var contracts = Load("Demo.Api").GetTypes()
            .Concat(Load("Demo.Features").GetTypes()
                .Where(type => type.Name.EndsWith("Request", StringComparison.Ordinal)
                    || type.Name.EndsWith("Response", StringComparison.Ordinal)));

        contracts.SelectMany(DateTimeProperties).ShouldBeEmpty();
    }

    [Fact]
    public void The_instant_rule_sees_lists_arrays_and_dictionaries() =>
        DateTimeProperties(typeof(Sample)).Count().ShouldBe(typeof(Sample).GetProperties(PublicInstance).Length);

    private static IEnumerable<string> DateTimeProperties(Type type) =>
        type.GetProperties(PublicInstance)
            .Where(property => HoldsDateTime(property.PropertyType))
            .Select(property => $"{type.FullName}.{property.Name}");

    private static bool HoldsDateTime(Type type) =>
        type == typeof(DateTime)
        || (type.GetElementType() is { } element && HoldsDateTime(element))
        || type.GetGenericArguments().Any(HoldsDateTime);

    private sealed class Sample
    {
        public DateTime One { get; init; }

        public DateTime? Optional { get; init; }

        public DateTime[] Array { get; init; } = [];

        public IReadOnlyList<DateTime> List { get; init; } = [];

        public IReadOnlyDictionary<string, DateTime?> ByName { get; init; } = new Dictionary<string, DateTime?>();
    }

    private static Assembly Load(string name) => Assembly.Load(new AssemblyName(name));
}
