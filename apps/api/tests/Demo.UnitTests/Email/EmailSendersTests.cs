using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using Demo.Integrations.Email;
using Demo.Jobs;
using Demo.Platform.Email;
using Microsoft.Extensions.Options;

namespace Demo.UnitTests.Email;

public sealed class EmailSendersTests
{
    [Theory]
    [InlineData("owner@bean.test", false, false)]
    [InlineData("owner@bean.test", true, true)]
    [InlineData("alex@example.test", false, true)]
    [InlineData("ALEX@EXAMPLE.TEST", false, true)]
    [InlineData("alex@example.test.", false, true)]
    [InlineData("Alex <alex@example.test>", false, true)]
    [InlineData("not an address", false, true)]
    [InlineData("alex@example.test.evil", false, false)]
    [InlineData("owner@harbor-grill.example.test", false, true)]
    [InlineData("admin@test-accounts.example.test.", false, true)]
    [InlineData("x@evilexample.test", false, false)]
    public void Demo_mail_seeded_addresses_and_anything_unclear_stay_in_the_app(string to, bool demo, bool staysInApp) =>
        EmailSenders.StaysInApp(new EmailMessage(to, "Subject", "Body", Demo: demo)).ShouldBe(staysInApp);

    [Theory]
    [InlineData("owner@bean.test", "owner@bean.test")]
    [InlineData("Owner <owner@bean.test>", null)]
    [InlineData("owner@bean.test ", null)]
    [InlineData("a@bean.test, b@bean.test", null)]
    [InlineData("nobody", null)]
    public void Only_one_plain_address_is_a_recipient(string to, string? plain) =>
        EmailSenders.PlainAddress(to).ShouldBe(plain);

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(4, 240)]
    [InlineData(7, 1920)]
    [InlineData(8, 3600)]
    [InlineData(20, 3600)]
    public void The_wait_doubles_from_thirty_seconds_up_to_an_hour(int attempts, int seconds) =>
        EmailDeliveryJob.WaitAfter(attempts).ShouldBe(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void A_recipient_refused_for_good_is_permanent_and_any_other_server_failure_is_retried()
    {
        EmailDeliveryJob.IsPermanent(new SmtpFailedRecipientException(SmtpStatusCode.MailboxUnavailable, "nobody@bean.test")).ShouldBeTrue();
        EmailDeliveryJob.IsPermanent(new SmtpException(SmtpStatusCode.TransactionFailed)).ShouldBeFalse("a server-wide refusal may be our settings");
        EmailDeliveryJob.IsPermanent(new FormatException()).ShouldBeTrue();
        EmailDeliveryJob.IsPermanent(new SmtpFailedRecipientException(SmtpStatusCode.MailboxBusy, "nobody@bean.test")).ShouldBeFalse();
        EmailDeliveryJob.IsPermanent(new SmtpException(SmtpStatusCode.ServiceNotAvailable)).ShouldBeFalse();
        EmailDeliveryJob.IsPermanent(new SmtpException(SmtpStatusCode.GeneralFailure)).ShouldBeFalse();
        EmailDeliveryJob.IsPermanent(new TimeoutException()).ShouldBeFalse();
    }

    [Theory]
    [InlineData("mailpit", true)]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("smtp.example.com", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("", false)]
    public void Smtp_sends_only_to_a_catcher(string host, bool valid) =>
        SmtpOptions.IsValid(new SmtpOptions { Host = host }).ShouldBe(valid);

    [Theory]
    [InlineData("00:00:30", true)]
    [InlineData("00:01:00", true)]
    [InlineData("00:00:00", false)]
    [InlineData("30", false)]
    public void A_send_may_wait_a_minute_at_most(string timeout, bool valid) =>
        SmtpOptions.IsValid(new SmtpOptions { Host = "mailpit", Timeout = TimeSpan.Parse(timeout, CultureInfo.InvariantCulture) })
            .ShouldBe(valid);

    [Fact]
    public async Task A_server_that_never_confirms_the_message_ends_the_send_in_time()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var answering = AnswerUntilTheMessageEndsAsync(server, TestContext.Current.CancellationToken);
        var sender = new SmtpEmailSender(Options.Create(new SmtpOptions
        {
            Host = "127.0.0.1",
            Port = ((IPEndPoint)server.LocalEndpoint).Port,
            Timeout = TimeSpan.FromSeconds(1),
        }));

        await Should.ThrowAsync<SmtpException>(() => sender
            .SendAsync(new EmailMessage("owner@bean.test", "S", "B"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        (await answering).ShouldBeTrue("the message was handed over");
    }

    private static async Task<bool> AnswerUntilTheMessageEndsAsync(TcpListener server, CancellationToken cancellationToken)
    {
        using var client = await server.AcceptTcpClientAsync(cancellationToken);
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
        await using var writer = new StreamWriter(client.GetStream(), Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
        await writer.WriteLineAsync("220 ready");
        var inMessage = false;
        var ended = false;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            ended |= inMessage && line == ".";
            if (inMessage)
            {
                continue;
            }

            inMessage = line == "DATA";
            await writer.WriteLineAsync(inMessage ? "354 go on" : "250 ok");
        }

        return ended;
    }

    [Fact]
    public async Task The_guard_sends_demo_mail_in_the_app_and_the_rest_through_the_configured_sender()
    {
        var configured = new RecordingSender();
        var guard = new DemoMailGuard(configured, new InAppEmailSender());

        var demo = await guard.SendAsync(new EmailMessage("visitor@bean.test", "S", "B", Demo: true), TestContext.Current.CancellationToken);
        var seeded = await guard.SendAsync(new EmailMessage("alex@example.test", "S", "B"), TestContext.Current.CancellationToken);
        var real = await guard.SendAsync(new EmailMessage("owner@bean.test", "S", "B"), TestContext.Current.CancellationToken);

        demo.Sender.ShouldBe(EmailSenders.InApp);
        seeded.Sender.ShouldBe(EmailSenders.InApp);
        real.Sender.ShouldBe("recording");
        configured.Sent.ShouldBe(["owner@bean.test"]);
    }

    private sealed class RecordingSender : IEmailSender
    {
        public List<string> Sent { get; } = [];

        public string Name => "recording";

        public Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message.To);
            return Task.FromResult(new EmailSent(Name, "id"));
        }
    }
}
