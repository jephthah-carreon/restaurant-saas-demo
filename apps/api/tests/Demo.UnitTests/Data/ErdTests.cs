using Demo.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.UnitTests.Data;

/// <summary>
/// Keeps <c>docs/diagrams/c1-erd.md</c> drawn from the EF model (D9.1, D26.2). After a model change, run these tests
/// with <c>UPDATE_ERD=1</c> to rewrite the diagram, then commit it.
/// </summary>
public sealed class ErdTests
{
    private const string Start = "<!-- erd:start (generated from the EF model by ErdTests; do not edit) -->";
    private const string End = "<!-- erd:end -->";

    private static readonly string _erdPath = Path.Combine(RepositoryRoot(), "docs", "diagrams", "c1-erd.md");

    [Fact]
    public void The_committed_erd_matches_the_ef_model()
    {
        var expected = Block(MermaidErd.Write(RelationalModel()));
        var document = File.ReadAllText(_erdPath).ReplaceLineEndings("\n");
        var start = document.IndexOf(Start, StringComparison.Ordinal);
        var end = document.IndexOf(End, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"{_erdPath} has no {Start} marker.");
        end.ShouldBeGreaterThan(start, $"{_erdPath} has no {End} marker after the start marker.");

        var committed = document[start..(end + End.Length)];
        if (committed != expected && Environment.GetEnvironmentVariable("UPDATE_ERD") == "1")
        {
            File.WriteAllText(_erdPath, document.Replace(committed, expected, StringComparison.Ordinal));
            return;
        }

        committed.ShouldBe(expected, "The ERD differs from the EF model. Run the unit tests with UPDATE_ERD=1 and commit docs/diagrams/c1-erd.md.");
    }

    [Fact]
    public void The_erd_draws_every_table_key_and_link_in_the_model()
    {
        var model = RelationalModel();
        var erd = MermaidErd.Write(model);

        foreach (var table in model.Tables)
        {
            erd.ShouldContain($"    {table.Name} {{");
        }

        erd.ShouldContain("        uniqueidentifier Id PK");
        erd.ShouldContain("Role ||--o{ Membership : \"TenantId, RoleId\"");
        erd.ShouldContain("Tenant ||--o{ TenantHost : \"TenantId\"", Case.Sensitive, "One primary host per tenant is a filtered index, not a one-to-one link.");
        erd.ShouldContain("Tenant ||--o| TenantSettings : \"TenantId\"");
        erd.ShouldContain("        varchar Host UK");
        erd.ShouldContain("        datetime2 ArchivedAtUtc \"null\"");
        model.Tables.Sum(table => table.ForeignKeyConstraints.Count())
            .ShouldBe(erd.Split('\n').Count(line => line.Contains("--", StringComparison.Ordinal)));
    }

    private static string Block(string erd) => $"{Start}\n\n```mermaid\n{erd}```\n\n{End}";

    private static IRelationalModel RelationalModel()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Demo", "Server=model-only;Database=Demo")])
                .Build())
            .AddDemoData()
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<DemoDbContext>().GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Demo.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Demo.slnx was not found above the test output directory.");
    }
}
