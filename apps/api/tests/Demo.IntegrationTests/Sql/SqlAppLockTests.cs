using Demo.Data.Connections;
using Demo.Data.Locking;
using Microsoft.Extensions.Configuration;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SqlAppLockTests(SqlServerFixture sql)
{
    private readonly SqlAppLock _appLock = new(new SqlConnectionFactory(new ConfigurationBuilder()
        .AddInMemoryCollection([new("ConnectionStrings:Demo", sql.ConnectionStringFor(DbLogin.Jobs))])
        .Build()));

    [Fact]
    public async Task A_held_lock_cannot_be_taken_again()
    {
        await using var first = await AcquireAsync("job:held");

        first.ShouldNotBeNull();
        (await AcquireAsync("job:held")).ShouldBeNull();
    }

    [Fact]
    public async Task A_released_lock_can_be_taken_again()
    {
        var first = await AcquireAsync("job:released");
        first.ShouldNotBeNull();
        await first.DisposeAsync();

        await using var second = await AcquireAsync("job:released");

        second.ShouldNotBeNull();
    }

    [Fact]
    public async Task Different_resources_do_not_block_each_other()
    {
        await using var first = await AcquireAsync("job:one");
        await using var second = await AcquireAsync("job:two");

        first.ShouldNotBeNull();
        second.ShouldNotBeNull();
    }

    [Fact]
    public async Task Disposing_a_handle_twice_releases_once_and_does_not_throw()
    {
        var handle = await AcquireAsync("job:twice");
        handle.ShouldNotBeNull();
        await handle.DisposeAsync();

        await Should.NotThrowAsync(async () => await handle.DisposeAsync());
        await using var next = await AcquireAsync("job:twice");
        next.ShouldNotBeNull();
    }

    private Task<IAsyncDisposable?> AcquireAsync(string resource) =>
        _appLock.TryAcquireAsync(resource, TestContext.Current.CancellationToken);
}
