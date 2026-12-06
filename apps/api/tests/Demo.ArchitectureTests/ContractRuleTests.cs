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

        var dateTimeProperties = contracts
            .SelectMany(type => type.GetProperties(PublicInstance)
                .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(DateTime))
                .Select(property => $"{type.FullName}.{property.Name}"));

        dateTimeProperties.ShouldBeEmpty();
    }

    private static Assembly Load(string name) => Assembly.Load(new AssemblyName(name));
}
