using Demo.Data.Identity;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Platform staff accounts live in their own tables in the platform schema, which only the platform login may change
/// (D1.2c, D6.5), and keep recovery codes as hashes like tenant accounts.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformAccountTests(SqlServerFixture sql) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_platform_login_creates_a_platform_account_in_its_own_table()
    {
        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        var email = SignInRows.NewEmail("staff");

        var user = new PlatformUser { UserName = email, Email = email, DisplayName = "Staff" };
        var created = await users.CreateAsync(user, SignInRows.NewPassword());

        created.Succeeded.ShouldBeTrue(string.Join("; ", created.Errors.Select(error => error.Code)));
        (await CountAsync("SELECT COUNT(*) FROM [platform].PlatformUser WHERE Id = @id", user.Id)).ShouldBe(1);
        (await CountAsync("SELECT COUNT(*) FROM [identity].[User] WHERE Id = @id", user.Id)).ShouldBe(0);
        (await users.FindByEmailAsync(email))!.Id.ShouldBe(user.Id);
    }

    [Fact]
    public async Task The_tenant_login_cannot_create_a_platform_account()
    {
        await using var services = Services(DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        var email = SignInRows.NewEmail("staff");

        var exception = await Should.ThrowAsync<SqlException>(() =>
            users.CreateAsync(new PlatformUser { UserName = email, Email = email, DisplayName = "Staff" }));

        exception.Number.ShouldBe(229);
    }

    [Theory]
    [InlineData(DbLogin.TenantApi, "PlatformUser")]
    [InlineData(DbLogin.TenantApi, "PlatformUserToken")]
    [InlineData(DbLogin.TenantApi, "PlatformUserPasskey")]
    [InlineData(DbLogin.Jobs, "PlatformUser")]
    [InlineData(DbLogin.Jobs, "PlatformUserToken")]
    [InlineData(DbLogin.Jobs, "PlatformUserPasskey")]
    public async Task Only_the_platform_login_can_read_platform_staff_credentials(DbLogin login, string table)
    {
        await using var connection = await sql.OpenAsync(login);
        await using var command = new SqlCommand($"SELECT COUNT(*) FROM [platform].[{table}]", connection);

        var exception = await Should.ThrowAsync<SqlException>(() => command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        exception.Number.ShouldBe(229);
    }

    [Theory]
    [InlineData(DbLogin.PlatformApi, "SELECT COUNT(*) FROM [identity].[UserToken]", 229)]
    [InlineData(DbLogin.PlatformApi, "SELECT COUNT(*) FROM [identity].[UserPasskey]", 229)]
    [InlineData(DbLogin.PlatformApi, "SELECT MAX([PasswordHash]) FROM [identity].[User]", 230)]
    [InlineData(DbLogin.PlatformApi, "SELECT MAX([SecurityStamp]) FROM [identity].[User]", 230)]
    [InlineData(DbLogin.Jobs, "SELECT COUNT(*) FROM [identity].[UserToken]", 229)]
    [InlineData(DbLogin.Jobs, "SELECT COUNT(*) FROM [identity].[UserPasskey]", 229)]
    [InlineData(DbLogin.Jobs, "SELECT MAX([PasswordHash]) FROM [identity].[User]", 230)]
    [InlineData(DbLogin.Jobs, "SELECT MAX([SecurityStamp]) FROM [identity].[User]", 230)]
    public async Task Only_the_tenant_login_can_read_restaurant_account_credentials(DbLogin login, string query, int deniedError)
    {
        await using var connection = await sql.OpenAsync(login);
        await using var command = new SqlCommand(query, connection);

        var exception = await Should.ThrowAsync<SqlException>(() => command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        exception.Number.ShouldBe(deniedError);
    }

    [Theory]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    public async Task The_other_logins_still_read_restaurant_accounts_without_their_secrets(DbLogin login)
    {
        await using var connection = await sql.OpenAsync(login);
        await using var command = new SqlCommand("SELECT COUNT([Email]) FROM [identity].[User]", connection);

        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).ShouldBeOfType<int>();
    }

    [Fact]
    public async Task Recovery_codes_are_stored_only_as_hashes_and_work_once()
    {
        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        var email = SignInRows.NewEmail("staff");
        var user = new PlatformUser { UserName = email, Email = email, DisplayName = "Staff" };
        (await users.CreateAsync(user)).Succeeded.ShouldBeTrue();

        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();
        var stored = await StoredCodesAsync(user.Id);

        stored.Split(';').Length.ShouldBe(10);
        codes.ShouldAllBe(code => !stored.Contains(code) && stored.Contains(RecoveryCodes.Hash(user.Id, code)));
        (await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded.ShouldBeTrue();
        (await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded.ShouldBeFalse();
        (await users.CountRecoveryCodesAsync(user)).ShouldBe(9);
    }

    private ServiceProvider Services(DbLogin login) => sql.CreateServices(TimeProvider.System, services => services
        .AddLogging()
        .AddIdentityCore<PlatformUser>()
        .AddUserStore<PlatformUserStore>(), login);

    private async Task<int> CountAsync(string query, Guid id)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@id", id);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task<string> StoredCodesAsync(Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT Value FROM [platform].PlatformUserToken
            WHERE UserId = @user AND LoginProvider = N'[AspNetUserStore]' AND Name = N'RecoveryCodes'
            """, connection);
        command.Parameters.AddWithValue("@user", userId);
        return (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
