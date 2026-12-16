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
    public void A_required_link_is_one_to_many_and_an_optional_one_starts_with_zero_or_one()
    {
        var erd = MermaidErd.Write(SampleModel());

        erd.ShouldContain("    Parent ||--o{ Child : \"ParentId\"");
        erd.ShouldContain("    Parent |o--o{ OptionalChild : \"ParentId\"");
    }

    [Fact]
    public void A_unique_link_is_one_to_one_unless_its_index_has_a_filter_of_its_own()
    {
        var erd = MermaidErd.Write(SampleModel());

        erd.ShouldContain("    Parent ||--o| Detail : \"ParentId\"");
        erd.ShouldContain("    Parent |o--o| OptionalDetail : \"ParentId\"");
        erd.ShouldContain("    Parent ||--o{ Primary : \"ParentId\"");
    }

    [Fact]
    public void Keys_name_primary_foreign_and_single_column_unique_keys()
    {
        var erd = MermaidErd.Write(SampleModel());

        erd.ShouldContain("        int Id PK\n");
        erd.ShouldContain("        int ParentId FK,UK\n");
        erd.ShouldContain("        nvarchar Code UK \"null\"\n");
        erd.ShouldContain("        int ParentId FK\n");
        erd.ShouldNotContain("Id PK,UK");
    }

    [Fact]
    public void A_composite_link_keeps_its_column_order()
    {
        var erd = MermaidErd.Write(SampleModel());

        erd.ShouldContain("    Pair ||--o{ PairChild : \"PairB, PairA\"");
    }

    [Fact]
    public void Tables_columns_and_links_come_out_in_one_order()
    {
        var erd = MermaidErd.Write(SampleModel());

        erd.ShouldBe(MermaidErd.Write(SampleModel()));
        erd.IndexOf("    Child {", StringComparison.Ordinal).ShouldBeLessThan(erd.IndexOf("    Parent {", StringComparison.Ordinal));
        erd.IndexOf("        nvarchar Code", StringComparison.Ordinal).ShouldBeLessThan(erd.IndexOf("        nvarchar Name", StringComparison.Ordinal));
    }

    private static string Block(string erd) => $"{Start}\n\n```mermaid\n{erd}```\n\n{End}";

    private static IRelationalModel SampleModel()
    {
        using var db = new SampleContext();
        return db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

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

    private sealed class SampleContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseSqlServer("Server=model-only;Database=Sample");

        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.HasDefaultSchema("app");
            builder.Entity<Parent>(parent =>
            {
                parent.Property(row => row.Name).HasMaxLength(50);
                parent.Property(row => row.Code).HasMaxLength(10);
                parent.HasIndex(row => row.Code).IsUnique();
            });
            builder.Entity<Child>().HasOne<Parent>().WithMany().HasForeignKey(row => row.ParentId);
            builder.Entity<OptionalChild>().HasOne<Parent>().WithMany().HasForeignKey(row => row.ParentId);
            builder.Entity<Detail>().HasOne<Parent>().WithOne().HasForeignKey<Detail>(row => row.ParentId);
            builder.Entity<OptionalDetail>().HasOne<Parent>().WithOne().HasForeignKey<OptionalDetail>(row => row.ParentId);
            builder.Entity<Primary>(primary =>
            {
                primary.HasOne<Parent>().WithMany().HasForeignKey(row => row.ParentId);
                primary.HasIndex(row => row.ParentId).IsUnique().HasFilter("[IsPrimary] = 1");
            });
            builder.Entity<Pair>().HasKey(row => new { row.B, row.A });
            builder.Entity<PairChild>().HasOne<Pair>().WithMany().HasForeignKey(row => new { row.PairB, row.PairA });
        }
    }

    private sealed record Parent(int Id, string Name, string? Code);

    private sealed record Child(int Id, int ParentId);

    private sealed record OptionalChild(int Id, int? ParentId);

    private sealed record Detail(int Id, int ParentId);

    private sealed record OptionalDetail(int Id, int? ParentId);

    private sealed record Primary(int Id, int ParentId, bool IsPrimary);

    private sealed record Pair(int A, int B);

    private sealed record PairChild(int Id, int PairA, int PairB);
}
