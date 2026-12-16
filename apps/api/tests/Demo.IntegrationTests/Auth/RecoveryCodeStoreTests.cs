using Demo.Data;
using Demo.Data.Identity;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Auth;

/// <summary>Recovery codes through Identity's user manager and the hashing store, against SQL Server.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RecoveryCodeStoreTests(SqlServerFixture sql) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Ten_new_codes_are_stored_only_as_hashes()
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await NewUserAsync(users);

        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();

        codes.Count.ShouldBe(10);
        var stored = await StoredCodesAsync(user.Id);
        stored.Split(';').Length.ShouldBe(10);
        stored.Split(';').ShouldAllBe(hash => hash.Length == 64);
        foreach (var code in codes)
        {
            stored.ShouldNotContain(code);
            stored.ShouldContain(RecoveryCodes.Hash(user.Id, code));
        }

        (await users.CountRecoveryCodesAsync(user)).ShouldBe(10);
    }

    [Fact]
    public async Task A_code_works_once_however_it_is_typed()
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await NewUserAsync(users);
        var code = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.First();

        (await users.RedeemTwoFactorRecoveryCodeAsync(user, $"  {code.ToLowerInvariant()} ")).Succeeded.ShouldBeTrue();
        (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded.ShouldBeFalse();
        (await users.CountRecoveryCodesAsync(user)).ShouldBe(9);
        (await StoredCodesAsync(user.Id)).ShouldNotContain(RecoveryCodes.Hash(user.Id, code));
    }

    [Fact]
    public async Task New_codes_void_the_old_ones()
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await NewUserAsync(users);
        var old = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.First();

        await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);

        (await users.RedeemTwoFactorRecoveryCodeAsync(user, old)).Succeeded.ShouldBeFalse();
        (await users.CountRecoveryCodesAsync(user)).ShouldBe(10);
    }

    private ServiceProvider Services() => sql.CreateServices(TimeProvider.System, services => services
        .AddLogging()
        .AddIdentityCore<User>()
        .AddEntityFrameworkStores<DemoDbContext>()
        .AddUserStore<DemoUserStore>());

    private static async Task<User> NewUserAsync(UserManager<User> users)
    {
        var email = SignInRows.NewEmail("codes");
        var user = new User { UserName = email, Email = email };
        (await users.CreateAsync(user)).Succeeded.ShouldBeTrue();
        return user;
    }

    private async Task<string> StoredCodesAsync(Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT Value FROM [identity].UserToken
            WHERE UserId = @user AND LoginProvider = N'[AspNetUserStore]' AND Name = N'RecoveryCodes'
            """, connection);
        command.Parameters.AddWithValue("@user", userId);
        return (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
