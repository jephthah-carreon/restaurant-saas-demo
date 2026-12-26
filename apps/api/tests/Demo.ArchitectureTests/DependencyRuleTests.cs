using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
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
    private static readonly ArchAssembly _dataAssembly = Load("Demo.Data");

    private static readonly Architecture _architecture = new ArchLoader()
        .LoadAssemblies(
            _apiAssembly,
            _workerAssembly,
            _platformAssembly,
            _featuresAssembly,
            _dataAssembly,
            _integrationsAssembly,
            Load("Demo.Jobs"),
            Load("Demo.Seed"))
        .Build();

    private static readonly Architecture _fixtures = new ArchLoader()
        .LoadAssemblies(typeof(DependencyRuleTests).Assembly)
        .Build();

    private const string BypassesFixture = "Demo.ArchitectureTests.Fixtures.ConnectionBypasses";

    /// <summary>Each module of Demo.Features, with the modules it may use.</summary>
    private static readonly Dictionary<string, string[]> _featureModules = new()
    {
        ["DemoRestaurants"] = [],
        ["Menus"] = [],
        ["Ordering"] = ["Menus", "Taxes"],
        ["Payments"] = ["Ordering"],
        ["Performance"] = ["Reporting"],
        ["Reporting"] = [],
        ["Storefront"] = [],
        ["Taxes"] = [],
    };

    public static TheoryData<string> VendorNamespaces => ["Stripe", "Resend", "Amazon", "MailKit", "MimeKit", "Sentry", "SkiaSharp", "ComputerysProfanityFilter"];

    public static TheoryData<string, string> ModulePairs =>
        [.. _featureModules.SelectMany(module => _featureModules.Keys
            .Where(other => other != module.Key && !module.Value.Contains(other))
            .Select(other => (module.Key, other)))];

    public static TheoryData<string> VendorsInUse => ["Stripe", "SkiaSharp", "ComputerysProfanityFilter"];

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
    [MemberData(nameof(VendorsInUse))]
    public void The_vendor_rule_sees_integrations_use_each_vendor(string vendorNamespace)
    {
        var rule = Types().That().ResideInAssembly(_integrationsAssembly)
            .Should().NotDependOnAny(Types(includeReferenced: true).That().ResideInNamespaceOrBelow(vendorNamespace));

        rule.HasNoViolations(_architecture).ShouldBeFalse();
    }

    [Fact]
    public void Every_feature_module_is_in_the_module_rule()
    {
        var modules = _featuresAssembly.GetTypes()
            .Select(type => type.Namespace)
            .Where(name => name?.StartsWith("Demo.Features.", StringComparison.Ordinal) == true)
            .Select(name => name!.Split('.')[2])
            .Distinct();

        modules.ShouldBe(_featureModules.Keys, ignoreOrder: true);
    }

    [Fact]
    public void Every_reference_the_module_rule_allows_is_used()
    {
        var unused = _featureModules
            .SelectMany(module => module.Value.Select(other => (Module: module.Key, Other: other)))
            .Where(pair => Types().That().ResideInNamespaceOrBelow($"Demo.Features.{pair.Module}")
                .Should().NotDependOnAny(Types().That().ResideInNamespaceOrBelow($"Demo.Features.{pair.Other}"))
                .HasNoViolations(_architecture));

        unused.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(ModulePairs))]
    public void Feature_module_depends_only_on_the_modules_it_may_use(string module, string other)
    {
        var rule = Types().That().ResideInNamespaceOrBelow($"Demo.Features.{module}")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceOrBelow($"Demo.Features.{other}"))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    [Theory]
    [InlineData("Microsoft.Data.SqlClient.SqlConnection")]
    [InlineData("Microsoft.Data.SqlClient.SqlClientFactory")]
    public void Only_the_connection_factory_makes_sql_connections(string sqlClientType)
    {
        var rule = Types().That().DoNotResideInNamespace("Demo.Data.Connections")
            .Should().NotDependOnAny(Types(includeReferenced: true).That().HaveFullName(sqlClientType))
            .WithoutRequiringPositiveResults();

        ShouldHaveNoViolations(rule);
    }

    [Fact]
    public void The_sql_connection_rule_sees_the_factory_make_one()
    {
        var rule = Types().That().ResideInNamespace("Demo.Data.Connections")
            .Should().NotDependOnAny(Types(includeReferenced: true).That()
                .HaveFullName("Microsoft.Data.SqlClient.SqlConnection"));

        rule.HasNoViolations(_architecture).ShouldBeFalse();
    }

    [Fact]
    public void Only_the_connection_factory_builds_sql_client_objects_from_a_connection_string()
    {
        ConnectionStringConstructorCalls(_architecture)
            .Where(call => call.Origin.Namespace.FullName != "Demo.Data.Connections")
            .Select(call => $"{call.Origin.FullName} calls {call.TargetMember.FullName}")
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_connection_string_rule_sees_bulk_copy_and_adapters()
    {
        var found = ConnectionStringConstructorCalls(_fixtures)
            .Where(call => call.Origin.FullName.StartsWith(BypassesFixture, StringComparison.Ordinal))
            .Select(call => call.TargetMember.DeclaringType.FullName)
            .Distinct();

        found.ShouldBe(["Microsoft.Data.SqlClient.SqlBulkCopy", "Microsoft.Data.SqlClient.SqlDataAdapter"], ignoreOrder: true);
    }

    [Fact]
    public void Only_the_connection_factory_opens_connections()
    {
        var openers = ConnectionOpeners(_architecture).Select(type => type.FullName).ToList();

        openers.ShouldNotBeEmpty();
        openers.ShouldAllBe(name => name.StartsWith("Demo.Data.Connections.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_open_rule_sees_a_connection_opened_in_a_lambda()
    {
        ConnectionOpeners(_fixtures)
            .Select(type => type.FullName)
            .ShouldContain(name => name.StartsWith(BypassesFixture, StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_connection_factory_reads_connection_strings()
    {
        var readers = _architecture.Types
            .Where(type => type.Dependencies.OfType<MethodCallDependency>()
                .Any(call => call.TargetMember.Name.StartsWith("GetConnectionString(", StringComparison.Ordinal)))
            .ToList();

        readers.ShouldNotBeEmpty();
        readers.ShouldAllBe(type => type.Namespace.FullName == "Demo.Data.Connections");
    }

    [Fact]
    public void Only_the_context_options_point_ef_core_at_sql_server()
    {
        var configurers = _architecture.Types
            .Where(type => type.Dependencies.Any(dependency =>
                dependency.Target.FullName == "Microsoft.EntityFrameworkCore.SqlServerDbContextOptionsExtensions"))
            .Select(type => type.FullName)
            .ToList();

        configurers.ShouldBe(["Demo.Data.DemoDbContextOptions"]);
    }

    [Fact]
    public void No_source_turns_off_every_query_filter()
    {
        IgnoreQueryFiltersCalls(_architecture)
            .Where(call => ParameterCount(call) == 1)
            .Select(call => $"{call.Origin.FullName} calls {call.TargetMember.FullName}")
            .ShouldBeEmpty();
    }

    [Fact]
    public void Only_the_data_layer_extensions_turn_query_filters_off_by_name()
    {
        var callers = IgnoreQueryFiltersCalls(_architecture)
            .Where(call => ParameterCount(call) == 2)
            .Select(call => call.Origin.FullName)
            .Distinct()
            .ToList();

        callers.ShouldBe(["Demo.Data.QueryableExtensions"]);
    }

    [Fact]
    public void The_query_filter_rule_tells_a_bare_call_from_a_named_one()
    {
        var calls = IgnoreQueryFiltersCalls(_fixtures).ToList();

        calls.Where(call => ParameterCount(call) == 1).Select(call => call.Origin.FullName).Distinct()
            .ShouldBe(["Demo.ArchitectureTests.Fixtures.QueryFilterBypasses"]);
        calls.Count(call => ParameterCount(call) == 1).ShouldBe(3);
        calls.Where(call => ParameterCount(call) == 2).Select(call => call.Origin.FullName)
            .ShouldBe(["Demo.ArchitectureTests.Fixtures.NamedQueryFilterUses"]);
    }

    private static IEnumerable<MethodCallDependency> IgnoreQueryFiltersCalls(Architecture architecture) =>
        architecture.Types.SelectMany(type => type.Dependencies.OfType<MethodCallDependency>()).Where(call =>
            call.TargetMember.DeclaringType.FullName == "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions"
            && call.TargetMember.Name.StartsWith("IgnoreQueryFilters", StringComparison.Ordinal));

    private static int ParameterCount(MethodCallDependency call) => ((MethodMember)call.TargetMember).Parameters.Count();

    private static IEnumerable<MethodCallDependency> ConnectionStringConstructorCalls(Architecture architecture) =>
        architecture.Types.SelectMany(type => type.Dependencies.OfType<MethodCallDependency>()).Where(call =>
            call.TargetMember.DeclaringType.FullName switch
            {
                "Microsoft.Data.SqlClient.SqlBulkCopy" =>
                    call.TargetMember.Name.StartsWith(".ctor(System.String", StringComparison.Ordinal),
                "Microsoft.Data.SqlClient.SqlDataAdapter" =>
                    call.TargetMember.Name == ".ctor(System.String,System.String)",
                _ => false,
            });

    private static IEnumerable<IType> ConnectionOpeners(Architecture architecture) =>
        architecture.Types.Where(type => type.Dependencies.OfType<MethodCallDependency>().Any(call =>
            call.TargetMember.DeclaringType.FullName is "System.Data.Common.DbConnection" or "Microsoft.Data.SqlClient.SqlConnection"
            && call.TargetMember.Name.StartsWith("Open", StringComparison.Ordinal)));

    private static void ShouldHaveNoViolations(ArchRule<IType> rule) =>
        rule.Evaluate(_architecture)
            .Where(result => !result.Passed)
            .Select(result => result.Description)
            .ShouldBeEmpty();

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
