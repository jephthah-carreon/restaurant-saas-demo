using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Security;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Demo.IntegrationTests.Audit;

/// <summary>D5.3, D1.2n layer 3: per-tenant hash chains with a key outside the database, and the verifier that checks them.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AuditChainTests(SqlServerFixture sql) : IAsyncLifetime
{
    private Guid _tenant;
    private Guid _other;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "chain");
        _other = await TenantRows.AddPlacedTenantAsync(sql, "chain-other");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Each_tenant_has_its_own_gap_free_chain_that_verifies()
    {
        await WriteAsync(_tenant, "one", "two", "three");
        await WriteAsync(_other, "four");

        var chain = await ChainAsync(_tenant);
        chain.Select(row => row.Seq).ShouldBe([1L, 2L, 3L]);
        chain[0].PrevHash.ShouldBe(new byte[32]);
        chain[1].PrevHash.ShouldBe(chain[0].Hash);
        chain[2].PrevHash.ShouldBe(chain[1].Hash);
        chain.ShouldAllBe(row => row.KeyId == TestSigningKeys.AuditChainKeyId && row.ChainVersion == 2);
        (await ChainAsync(_other)).ShouldHaveSingleItem().Seq.ShouldBe(1L);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Saves_at_the_same_time_still_make_one_unbroken_chain()
    {
        await Task.WhenAll(Enumerable.Range(0, 12).Select(index => WriteAsync(_tenant, $"parallel-{index}")));

        (await ChainAsync(_tenant)).Select(row => row.Seq).ShouldBe(Enumerable.Range(1, 12).Select(seq => (long)seq));
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_changed_in_the_database_is_found()
    {
        await WriteAsync(_tenant, "one", "two", "three");
        await WriteAsync(_other, "four");

        await AsOwnerAsync($"UPDATE audit.AuditLog SET Reason = N'quietly edited' WHERE TenantId = '{_tenant}' AND Seq = 2");

        var found = (await VerifyAllAsync()).ShouldHaveSingleItem();
        found.TenantId.ShouldBe(_tenant);
        found.Seq.ShouldBe(2);
        found.Problem.ShouldContain("hash");
    }

    [Fact]
    public async Task A_demo_session_edited_in_the_database_is_found()
    {
        var demoSession = Guid.NewGuid();
        await WriteAsync(_tenant, demoSession, "one", "two");
        (await ChainAsync(_tenant)).ShouldAllBe(row => row.DemoSessionId == demoSession && row.ChainVersion == 2);

        await AsOwnerAsync($"UPDATE audit.AuditLog SET DemoSessionId = NEWID() WHERE TenantId = '{_tenant}' AND Seq = 2");

        var found = (await VerifyAllAsync()).ShouldHaveSingleItem();
        found.Seq.ShouldBe(2);
        found.Problem.ShouldContain("hash");
    }

    [Fact]
    public async Task An_entry_written_with_version_1_before_the_demo_session_column_still_verifies()
    {
        await WriteAsync(_tenant, "one");
        var entry = (await ChainAsync(_tenant)).ShouldHaveSingleItem();
        entry.ChainVersion = 1;
        var v1Hash = Convert.ToHexString(AuditChain.Hash(entry, TestSigningKeys.AuditChainKey));

        await AsOwnerAsync($"UPDATE audit.AuditLog SET ChainVersion = 1, Hash = 0x{v1Hash} WHERE Id = '{entry.Id}'");

        (await VerifyAllAsync()).ShouldBeEmpty();

        await AsOwnerAsync($"UPDATE audit.AuditLog SET DemoSessionId = NEWID() WHERE Id = '{entry.Id}'");

        (await VerifyAllAsync()).ShouldHaveSingleItem().Problem.ShouldContain("demo session");
    }

    [Fact]
    public async Task An_entry_removed_from_the_database_is_found()
    {
        await WriteAsync(_tenant, "one", "two", "three");

        await AsOwnerAsync($"DELETE FROM audit.AuditLog WHERE TenantId = '{_tenant}' AND Seq = 2");

        var found = (await VerifyAllAsync()).ShouldHaveSingleItem();
        found.Seq.ShouldBe(3);
        found.Problem.ShouldContain("missing");
    }

    [Fact]
    public async Task An_entry_rehashed_without_the_key_is_found()
    {
        await WriteAsync(_tenant, "one", "two");

        await AsOwnerAsync($"""
            UPDATE audit.AuditLog SET Reason = N'forged', Hash = HASHBYTES('SHA2_256', N'forged')
            WHERE TenantId = '{_tenant}' AND Seq = 2
            """);

        (await VerifyAllAsync()).ShouldHaveSingleItem().Seq.ShouldBe(2);
    }

    [Fact]
    public async Task An_entry_signed_with_a_key_that_is_not_configured_is_found()
    {
        await WriteAsync(_tenant, "one");

        await AsOwnerAsync($"UPDATE audit.AuditLog SET KeyId = 'gone' WHERE TenantId = '{_tenant}'");

        (await VerifyAllAsync()).ShouldHaveSingleItem().Problem.ShouldContain("isn't configured");
    }

    [Fact]
    public async Task The_nightly_job_fails_when_a_chain_is_broken_and_passes_when_none_is()
    {
        await WriteAsync(_tenant, "one", "two");
        await RunJobAsync();

        await AsOwnerAsync($"UPDATE audit.AuditLog SET Action = 'probe.edited' WHERE TenantId = '{_tenant}' AND Seq = 1");

        var failure = await Should.ThrowAsync<AuditChainBrokenException>(RunJobAsync);
        failure.Breaks.ShouldHaveSingleItem().TenantId.ShouldBe(_tenant);
        failure.ShouldBeAssignableTo<JobFoundProblemException>("trying again early finds the same break");
    }

    [Fact]
    public async Task A_synchronous_save_is_chained_too()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        scope.ServiceProvider.GetRequiredService<IAuditWriter>().Record(new AuditIntent("probe.sync"));
        scope.ServiceProvider.GetRequiredService<DemoDbContext>().SaveChanges();

        (await ChainAsync(_tenant)).ShouldHaveSingleItem().Seq.ShouldBe(1L);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_save_in_the_callers_transaction_holds_the_chain_until_the_caller_commits()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using (var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            scope.ServiceProvider.GetRequiredService<IAuditWriter>().Record(new AuditIntent("probe.first"));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            var waiting = WriteAsync(_tenant, "second");
            await Task.Delay(500, TestContext.Current.CancellationToken);
            waiting.IsCompleted.ShouldBeFalse();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            await waiting;
        }

        (await ChainAsync(_tenant)).Select(row => row.Action).ShouldBe(["probe.first", "probe.second"]);
    }

    [Fact]
    public async Task A_save_that_fails_before_writing_lets_the_next_save_through_and_retries_once()
    {
        var keyFails = true;
        await using var services = sql.CreateServices(
            TimeProvider.System,
            services => services.AddSingleton<ISigningKeyProvider>(provider => new FlakyKeys(
                new ConfiguredSigningKeys(provider.GetRequiredService<IConfiguration>()), () => keyFails)),
            login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Stores.Add(new Store { Slug = "retry", Name = "retry", TimeZone = "America/Chicago", TaxMarket = Market.US });

        await Should.ThrowAsync<SigningKeyMissingException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        await WriteAsync(_tenant, "between");
        keyFails = false;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await ChainAsync(_tenant)).Select(row => row.Action).ShouldBe(["probe.between", "store.created"]);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_that_lost_a_race_lets_go_of_the_chain_and_the_next_save_goes_through(bool synchronous)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Stores.Add(new Store { Slug = "raced", Name = "raced", TimeZone = "America/Chicago", TaxMarket = Market.US });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        var store = await db.Stores.AsTracking().SingleAsync(row => row.Slug == "raced", TestContext.Current.CancellationToken);
        await AsOwnerAsync($"UPDATE app.Store SET Name = N'theirs' WHERE Id = '{store.Id}'");
        store.Name = "ours";

        await Should.ThrowAsync<DbUpdateConcurrencyException>(SaveAsync);
        db.Database.CurrentTransaction.ShouldBeNull();
        await WriteAsync(_tenant, "between");
        await db.Entry(store).ReloadAsync(TestContext.Current.CancellationToken);
        store.Name = "ours";
        await SaveAsync();

        (await ChainAsync(_tenant)).Select(row => row.Action).ShouldBe(["store.created", "probe.between", "store.updated"]);
        (await VerifyAllAsync()).ShouldBeEmpty();

        async Task SaveAsync()
        {
            if (synchronous)
            {
                db.SaveChanges();
            }
            else
            {
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }
        }
    }

    [Fact]
    public async Task One_save_can_extend_the_platform_chain_and_two_tenant_chains()
    {
        await WriteAsync(_tenant, "before");
        await using (var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs))
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            var actor = AuditContext.System("chain-test");
            foreach (var tenantId in new Guid?[] { _other, null, _tenant, null })
            {
                db.AuditLog.Add(AuditEntries.Create(actor, tenantId, DateTime.UtcNow, "probe.mixed", null, null, null));
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        (await ChainAsync(_tenant)).Select(row => row.Seq).ShouldBe([1L, 2L]);
        (await ChainAsync(_other)).Select(row => row.Seq).ShouldBe([1L]);
        (await ChainAsync(null)).Select(row => row.Seq).ShouldBe([1L, 2L]);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    private async Task RunJobAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var job = new AuditChainVerificationJob(
            scope.ServiceProvider.GetRequiredService<AuditChainVerifier>(), NullLogger<AuditChainVerificationJob>.Instance);
        await job.RunAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(TestContext.Current.CancellationToken);
    }

    private Task WriteAsync(Guid tenantId, params string[] actions) => WriteAsync(tenantId, demoSession: null, actions);

    private async Task WriteAsync(Guid tenantId, Guid? demoSession, params string[] actions)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services =>
        {
            if (demoSession is not null)
            {
                var holder = new AuditContextHolder();
                holder.Use(new AuditContext(ActorType.StaffMember, Guid.NewGuid(), "Owner", DemoSessionId: demoSession));
                services.AddScoped(_ => holder);
            }
        }, DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var writer = scope.ServiceProvider.GetRequiredService<IAuditWriter>();
        foreach (var action in actions)
        {
            writer.Record(new AuditIntent($"probe.{action}"));
        }

        await scope.ServiceProvider.GetRequiredService<DemoDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<AuditLogEntry>> ChainAsync(Guid? tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog
            .Where(row => row.TenantId == tenantId).OrderBy(row => row.Seq).ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task AsOwnerAsync(string statement)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new SqlCommand(statement, connection);
        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBePositive();
    }

    private sealed class FlakyKeys(ISigningKeyProvider inner, Func<bool> fails) : ISigningKeyProvider
    {
        public SigningKey Current(string purpose) => fails() ? throw new SigningKeyMissingException("Not yet.") : inner.Current(purpose);

        public SigningKey? Find(string purpose, string keyId) => inner.Find(purpose, keyId);
    }
}
