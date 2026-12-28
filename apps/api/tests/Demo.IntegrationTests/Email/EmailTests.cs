using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Demo.Data;
using Demo.Integrations.Email;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Email;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Email;

/// <summary>D7.4 (1), (6), D19.2 (3), (6): email is queued with the change, sent by the worker with retry, and demo mail never leaves.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class EmailTests(SqlServerFixture sql, MailpitFixture mailpit) : IClassFixture<MailpitFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        await mailpit.ClearAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "mail");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_email_is_queued_in_the_same_save_as_the_change_and_rolled_back_with_it()
    {
        await using var services = sql.CreateServices(_time);
        await InTenantAsync(services, _tenant, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            db.Stores.Add(new Store { Id = SequentialIds.New(), Name = "Boston", Slug = "boston", TimeZone = "UTC", TaxMarket = Market.US });
            scope.GetRequiredService<IEmailOutbox>().Enqueue(new EmailMessage("owner@bean.test", "Store added", "Boston is open."));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);

            await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            scope.GetRequiredService<IEmailOutbox>().Enqueue(new EmailMessage("owner@bean.test", "Rolled back", "Never sent."));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        });

        var email = (await EmailsAsync()).ShouldHaveSingleItem();
        email.TenantId.ShouldBe(_tenant);
        email.Subject.ShouldBe("Store added");
        email.Status.ShouldBe(EmailStatus.Pending);
        email.NextAttemptAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task The_worker_sends_through_mailpit_and_records_the_sender_and_its_message_id()
    {
        await QueueAsync(new EmailMessage("owner@bean.test", "Your invite: Café", "Welcome to Café.", "<p>Welcome to Café.</p>"));

        await RunJobAsync(MailpitSenders());

        (await mailpit.MessagesAsync()).ShouldBe([("owner@bean.test", "Your invite: Café")]);
        var caught = await mailpit.MessageAsync("owner@bean.test");
        caught.Text.Trim().ShouldBe("Welcome to Café.");
        caught.Html.ShouldContain("<p>Welcome to Café.</p>");
        var email = (await EmailsAsync()).Single();
        email.Status.ShouldBe(EmailStatus.Sent);
        email.Sender.ShouldBe(SmtpEmailSender.SenderName);
        email.ProviderMessageId.ShouldBe(caught.MessageId);
        email.SentAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
    }

    [Theory]
    [InlineData("visitor@bean.test", true)]
    [InlineData("alex@example.test", false)]
    public async Task Demo_mail_stays_in_the_app_even_when_mailpit_is_the_provider(string to, bool demo)
    {
        await QueueAsync(new EmailMessage(to, "Reset your password", "Link.", Demo: demo));

        await RunJobAsync(MailpitSenders());

        (await mailpit.MessagesAsync()).ShouldBeEmpty();
        var email = (await EmailsAsync()).Single();
        email.Status.ShouldBe(EmailStatus.Sent);
        email.Sender.ShouldBe(EmailSenders.InApp);
        email.ProviderMessageId.ShouldNotBeNull().ShouldStartWith("in-app:");
    }

    [Fact]
    public async Task The_in_app_provider_keeps_every_email_in_the_app()
    {
        await QueueAsync(new EmailMessage("owner@bean.test", "Your invite", "Welcome."));

        await RunJobAsync(new Dictionary<string, string?>());

        (await mailpit.MessagesAsync()).ShouldBeEmpty();
        (await EmailsAsync()).Single().Sender.ShouldBe(EmailSenders.InApp);
    }

    [Fact]
    public async Task A_failed_send_is_retried_with_growing_waits_and_marked_failed_after_the_last_attempt()
    {
        await QueueAsync(new EmailMessage("owner@bean.test", "Your invite", "Welcome."));
        var unreachable = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "Mailpit",
            ["Email:Smtp:Host"] = "127.0.0.1",
            ["Email:Smtp:Port"] = ClosedPort().ToString(CultureInfo.InvariantCulture),
        };

        await RunJobAsync(unreachable);

        var email = (await EmailsAsync()).Single();
        email.Status.ShouldBe(EmailStatus.Pending);
        email.Attempts.ShouldBe(1);
        email.LastError.ShouldNotBeNull().ShouldStartWith("SmtpException");
        email.NextAttemptAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime.AddSeconds(30));

        for (var attempt = 2; attempt <= EmailDeliveryJob.MaxAttempts; attempt++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            await RunJobAsync(unreachable);
        }

        email = (await EmailsAsync()).Single();
        email.Status.ShouldBe(EmailStatus.Failed);
        email.Attempts.ShouldBe(EmailDeliveryJob.MaxAttempts);
        email.SentAtUtc.ShouldBeNull();
    }

    [Theory]
    [InlineData("owner@bean.test", "too long", "Subject")]
    [InlineData("Owner <owner@bean.test>", "Invite", "To")]
    [InlineData("a@bean.test, b@bean.test", "Invite", "To")]
    [InlineData("owner@bean.test", "Invite\r\nBcc: x@evil.test", "Subject")]
    public async Task An_email_that_cant_be_sent_as_written_is_refused_before_anything_is_saved(string to, string subject, string field)
    {
        await using var services = sql.CreateServices(_time);
        await InTenantAsync(services, _tenant, scope =>
        {
            Should.Throw<ArgumentException>(() => scope.GetRequiredService<IEmailOutbox>()
                .Enqueue(new EmailMessage(to, subject == "too long" ? new string('s', 201) : subject, "Body"))).ParamName.ShouldBe(field);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task One_run_sends_every_tenants_due_email_and_leaves_email_not_yet_due()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "second");
        await QueueAsync(new EmailMessage("owner@bean.test", "First", "Body."));
        await QueueAsync(new EmailMessage("owner@second.test", "Second", "Body."), other);
        var runAt = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromSeconds(1));
        await QueueAsync(new EmailMessage("later@bean.test", "Later", "Body."));

        await RunJobAsync(MailpitSenders(), new FakeTimeProvider(runAt));

        (await mailpit.MessagesAsync()).Select(message => message.To).Order().ShouldBe(["owner@bean.test", "owner@second.test"]);
        var emails = await EmailsAsync();
        emails.Single(email => email.To == "owner@second.test").TenantId.ShouldBe(other);
        var later = emails.Single(email => email.To == "later@bean.test");
        later.Status.ShouldBe(EmailStatus.Pending);
        later.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task A_restaurant_cleared_during_a_run_does_not_hold_up_the_others()
    {
        var cleared = await TenantRows.AddPlacedTenantAsync(sql, "cleared");
        await QueueAsync(new EmailMessage("first@bean.test", "First", "Body."));
        _time.Advance(TimeSpan.FromSeconds(1));
        await QueueAsync(new EmailMessage("gone@cleared.test", "Gone", "Body."), cleared);
        _time.Advance(TimeSpan.FromSeconds(1));
        await QueueAsync(new EmailMessage("last@bean.test", "Last", "Body."));
        var sender = new ClearingSender(sql, cleared);

        await RunJobAsync([], sender: sender);

        sender.Sent.ShouldBe(["first@bean.test", "last@bean.test"]);
        (await EmailsAsync()).ShouldAllBe(email => email.Status == EmailStatus.Sent);
    }

    [Fact]
    public async Task An_email_whose_result_cant_be_saved_is_sent_again_only_as_often_as_a_failed_one()
    {
        await QueueAsync(new EmailMessage("owner@bean.test", "Your invite", "Welcome."));
        var sender = new CountingSender();
        await ExecuteAsync("ALTER TABLE ops.OutgoingEmail WITH NOCHECK ADD CONSTRAINT CK_Test_NeverSent CHECK (SentAtUtc IS NULL)");
        try
        {
            (await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync([], sender: sender))).Message
                .ShouldBe("Saving sent emails: 1 failed, the first with DbUpdateException: SQL Server error 547.");
            await RunJobAsync([], sender: sender);

            sender.Sent.ShouldBe(1);
            var email = (await EmailsAsync()).Single();
            (email.Attempts, email.NextAttemptAtUtc).ShouldBe((1, _time.GetUtcNow().UtcDateTime.AddSeconds(30)));

            for (var run = 0; run < EmailDeliveryJob.MaxAttempts + 2; run++)
            {
                _time.Advance(TimeSpan.FromHours(1));
                if (run < EmailDeliveryJob.MaxAttempts - 1)
                {
                    await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync([], sender: sender));
                }
                else
                {
                    await RunJobAsync([], sender: sender);
                }
            }
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE ops.OutgoingEmail DROP CONSTRAINT CK_Test_NeverSent");
        }

        sender.Sent.ShouldBe(EmailDeliveryJob.MaxAttempts);
        var last = (await EmailsAsync()).Single();
        (last.Status, last.Attempts).ShouldBe((EmailStatus.Failed, EmailDeliveryJob.MaxAttempts));
        last.LastError.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_send_cut_off_when_the_worker_stops_is_not_counted()
    {
        await QueueAsync(new EmailMessage("owner@bean.test", "Your invite", "Welcome."));
        using var stop = new CancellationTokenSource();

        await Should.ThrowAsync<OperationCanceledException>(() => RunJobAsync([], sender: new StoppedSender(stop), stopping: stop.Token));

        var email = (await EmailsAsync()).Single();
        (email.Status, email.Attempts, email.NextAttemptAtUtc)
            .ShouldBe((EmailStatus.Pending, 0, _time.GetUtcNow().UtcDateTime));
    }

    /// <summary>Stops the worker in the middle of a send.</summary>
    private sealed class StoppedSender(CancellationTokenSource stop) : IEmailSender
    {
        public string Name => "test";

        public async Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            await stop.CancelAsync();
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private sealed class CountingSender : IEmailSender
    {
        public string Name => "test";

        public int Sent { get; private set; }

        public Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent++;
            return Task.FromResult(new EmailSent(Name, "id"));
        }
    }

    /// <summary>A mail server so slow that a restaurant is cleared while it takes the first email.</summary>
    private sealed class ClearingSender(SqlServerFixture sql, Guid tenant) : IEmailSender
    {
        public string Name => "test";

        public List<string> Sent { get; } = [];

        public async Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message.To);
            await using var connection = await sql.OpenAsync();
            await using var command = new SqlCommand("EXEC sp_set_session_context N'TenantId', @t; DELETE FROM ops.OutgoingEmail WHERE TenantId = @t", connection);
            command.Parameters.AddWithValue("@t", tenant);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new(Name, "id");
        }
    }

    private Dictionary<string, string?> MailpitSenders() => new()
    {
        ["Email:Provider"] = "Mailpit",
        ["Email:Smtp:Host"] = mailpit.Host,
        ["Email:Smtp:Port"] = mailpit.Port.ToString(CultureInfo.InvariantCulture),
    };

    private static int ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private async Task QueueAsync(EmailMessage message, Guid? tenant = null)
    {
        await using var services = sql.CreateServices(_time);
        await InTenantAsync(services, tenant ?? _tenant, scope =>
        {
            scope.GetRequiredService<IEmailOutbox>().Enqueue(message);
            return scope.GetRequiredService<DemoDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        });
    }

    private async Task RunJobAsync(Dictionary<string, string?> settings, TimeProvider? at = null, IEmailSender? sender = null, CancellationToken? stopping = null)
    {
        await using var services = sql.CreateServices(at ?? _time, services =>
        {
            services.AddEmailSenders(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            if (sender is not null)
            {
                services.AddSingleton(sender);
            }

            services.AddLogging();
            services.AddScoped<EmailDeliveryJob>();
        }, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<EmailDeliveryJob>().RunAsync(stopping ?? TestContext.Current.CancellationToken);
    }

    private static async Task InTenantAsync(IServiceProvider services, Guid tenant, Func<IServiceProvider, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        await work(scope.ServiceProvider);
    }

    private async Task<List<OutgoingEmail>> EmailsAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().OutgoingEmails
            .IgnoreTenantFilter().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
    }
}
