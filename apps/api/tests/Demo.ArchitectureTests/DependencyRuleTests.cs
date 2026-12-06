using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchAssembly = System.Reflection.Assembly;

namespace Demo.ArchitectureTests;

public sealed class DependencyRuleTests
{
    private static readonly ArchAssembly _apiAssembly = Load("Demo.Api");
    private static readonly ArchAssembly _workerAssembly = Load("Demo.Worker");
    private static readonly ArchAssembly _platformAssembly = Load("Demo.Platform");
    private static readonly ArchAssembly _featuresAssembly = Load("Demo.Features");
    private static readonly ArchAssembly _integrationsAssembly = Load("Demo.Integrations");

    private static readonly Architecture _architecture = new ArchLoader()
        .LoadAssemblies(
            _apiAssembly,
            _workerAssembly,
            _platformAssembly,
            _featuresAssembly,
            Load("Demo.Data"),
            _integrationsAssembly,
            Load("Demo.Jobs"),
            Load("Demo.Seed"))
        .Build();

    private static readonly string[] _featureModules = ["Storefront", "Backoffice", "Platform"];

    public static TheoryData<string> VendorNamespaces => ["Stripe", "Resend", "Amazon", "MailKit", "MimeKit", "Sentry"];

    public static TheoryData<string, string> ModulePairs =>
        [.. _featureModules.SelectMany(module => _featureModules
            .Where(other => other != module)
            .Select(other => (module, other)))];

    [Fact]
    public void Every_source_assembly_is_loaded()
    {
        _architecture.Assemblies.Select(assembly => assembly.Name.Split(',')[0])
            .ShouldBe(
                ["Demo.Api", "Demo.Worker", "Demo.Platform", "Demo.Features", "Demo.Data", "Demo.Integrations", "Demo.Jobs", "Demo.Seed"],
                ignoreOrder: true);
    }

    [Fact]
    public void Platform_does_not_depend_on_features()
    {
        var rule = Types().That().ResideInAssembly(_platformAssembly)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(_featuresAssembly))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    [Fact]
    public void Only_api_and_worker_depend_on_integrations()
    {
        var rule = Types().That().DoNotResideInAssembly(_apiAssembly, _workerAssembly, _integrationsAssembly)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(_integrationsAssembly))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    [Theory]
    [MemberData(nameof(VendorNamespaces))]
    public void Only_integrations_use_vendor_sdks(string vendorNamespace)
    {
        var rule = Types().That().DoNotResideInAssembly(_integrationsAssembly)
            .Should().NotDependOnAny(Types(includeReferenced: true).That().ResideInNamespaceOrBelow(vendorNamespace))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    [Theory]
    [MemberData(nameof(ModulePairs))]
    public void Feature_module_does_not_depend_on_another_module(string module, string other)
    {
        var rule = Types().That().ResideInNamespaceOrBelow($"Demo.Features.{module}")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceOrBelow($"Demo.Features.{other}"))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    private static void ShouldHaveNoViolations(ArchRule<IType> rule) =>
        rule.Evaluate(_architecture)
            .Where(result => !result.Passed)
            .Select(result => result.Description)
            .ShouldBeEmpty();

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
