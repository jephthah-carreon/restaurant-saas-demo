using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using ArchAssembly = System.Reflection.Assembly;

namespace Demo.ArchitectureTests;

/// <summary>
/// D5.3 (3): bulk writes skip the audit interceptor, so they run only through <c>BulkAudit</c>, which writes a summary
/// entry. The few writers listed here change only tables the audit log doesn't cover (sessions, the sign-in lockout
/// counter, reset links, sent emails, handled outbox messages, webhook records, idempotency keys and job runs in <c>ops</c> and <c>identity</c>, demo
/// staff identities in <c>platform</c>, the summaries in <c>rpt</c>); a type on that list must never bulk-write an audited table, which review
/// checks, since the rule sees the call, not its target. Hand-written ADO.NET commands (<c>DbCommand.ExecuteNonQuery</c>)
/// are out of the rule's reach too: the code uses them only for application locks.
/// </summary>
public sealed class BulkWriteRuleTests
{
    private const string BulkAudit = "Demo.Data.Audit.BulkAudit";

    private static readonly string[] _unauditedTableWriters =
    [
        "Demo.Api.Auth.FailedAttempts",
        "Demo.Api.Auth.PasswordResets",
        "Demo.Api.Auth.SessionStore",
        "Demo.Api.Idempotency.IdempotencyKeys",
        "Demo.Api.DemoSignIn.DemoStaffCleanup",
        "Demo.Data.Connections.BulkCopies",
        "Demo.Data.Reporting.SalesSummaries",
        "Demo.Data.Support.SupportVisits",
        "Demo.Data.Support.TenantNoticeReads",
        "Demo.Data.Tenancy.VisitorRestaurantUse",
        "Demo.Jobs.ExpiredSessionsJob",
        "Demo.Jobs.JobRunRetentionJob",
        "Demo.Jobs.MessagingRetentionJob",
        "Demo.Seed.Volume.AddedRows",
    ];

    private static readonly Architecture _architecture = new ArchLoader()
        .LoadAssemblies(
            Load("Demo.Api"), Load("Demo.Worker"), Load("Demo.Platform"), Load("Demo.Features"), Load("Demo.Data"),
            Load("Demo.Integrations"), Load("Demo.Jobs"), Load("Demo.Seed"))
        .Build();

    private static readonly Architecture _fixtures = new ArchLoader()
        .LoadAssemblies(typeof(BulkWriteRuleTests).Assembly)
        .Build();

    [Fact]
    public void Bulk_writes_run_only_through_bulk_audit()
    {
        BulkWriters(_architecture)
            .Where(type => !IsOrIsInside(type, BulkAudit) && !_unauditedTableWriters.Any(allowed => IsOrIsInside(type, allowed)))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Bulk_audit_is_where_bulk_writes_happen()
    {
        BulkWriters(_architecture).ShouldContain(type => IsOrIsInside(type, BulkAudit));
    }

    [Fact]
    public void The_rule_sees_deletes_updates_in_lambdas_and_raw_sql()
    {
        var calls = _fixtures.Types
            .Where(type => IsOrIsInside(type.FullName, "Demo.ArchitectureTests.Fixtures.BulkWriteBypasses"))
            .SelectMany(type => type.Dependencies.OfType<MethodCallDependency>())
            .Where(IsBulkWrite)
            .Select(call => call.TargetMember.Name.Split('(')[0])
            .Distinct();

        calls.ShouldBe(["ExecuteDeleteAsync", "ExecuteUpdateAsync", "ExecuteSqlRawAsync"], ignoreOrder: true);
    }

    private static List<string> BulkWriters(Architecture architecture) => [.. architecture.Types
        .Where(type => type.Dependencies.Any(dependency =>
            dependency.Target.FullName == "Microsoft.Data.SqlClient.SqlBulkCopy"
            || (dependency is MethodCallDependency call && IsBulkWrite(call))))
        .Select(type => type.FullName)
        .Distinct()];

    private static bool IsBulkWrite(MethodCallDependency call)
    {
        var name = call.TargetMember.Name;
        return call.TargetMember.DeclaringType.FullName switch
        {
            "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions"
                or "Microsoft.EntityFrameworkCore.RelationalQueryableExtensions" =>
                name.StartsWith("ExecuteUpdate", StringComparison.Ordinal) || name.StartsWith("ExecuteDelete", StringComparison.Ordinal),
            "Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions" => name.StartsWith("ExecuteSql", StringComparison.Ordinal),
            _ => false,
        };
    }

    private static bool IsOrIsInside(string typeName, string outer) =>
        typeName == outer || typeName.StartsWith(outer + "+", StringComparison.Ordinal);

    private static ArchAssembly Load(string name) => ArchAssembly.Load(new AssemblyName(name));
}
