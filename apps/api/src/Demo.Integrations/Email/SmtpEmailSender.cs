using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Demo.Platform.Email;
using Microsoft.Extensions.Options;

namespace Demo.Integrations.Email;

/// <summary>Settings from <c>Email:Smtp</c>: the Mailpit catcher locally and in CI.</summary>
public sealed class SmtpOptions
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 1025;

    public string From { get; set; } = "Demo <no-reply@demo.localhost>";

    /// <summary>How long the server may take to answer. Once it has the whole message, a cancelled send still waits.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// A catcher host only: loopback, or a single-label Compose service name such as <c>mailpit</c>. A real relay would
    /// send real mail without D19.2 (5)\'s allowlist, caps and kill switch, so it is refused.
    /// </summary>
    public static bool IsValid(SmtpOptions options) =>
        options is { Port: >= 1 and <= 65535, Timeout.TotalMilliseconds: >= 1 and <= int.MaxValue }
        && IsCatcherHost(options.Host)
        && MailAddress.TryCreate(options.From, out _);

    private static bool IsCatcherHost(string host) =>
        !string.IsNullOrWhiteSpace(host)
        && (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip))
            || (!host.Contains('.', StringComparison.Ordinal) && Uri.CheckHostName(host) == UriHostNameType.Dns));
}

/// <summary>
/// Sends over plain SMTP to Mailpit (D19.2 (3)), which catches everything and lets tests read it back. Only for a
/// catcher (<see cref="SmtpOptions.IsValid"/>): a real provider gets its own sender over the provider's API.
/// </summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public const string SenderName = "mailpit";

    public string Name => SenderName;

    public async Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        var messageId = $"{Guid.NewGuid():N}@demo.localhost";
        using var mail = new MailMessage(new MailAddress(settings.From), new MailAddress(message.To))
        {
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.TextBody,
            BodyEncoding = Encoding.UTF8,
        };
        mail.Headers.Add("Message-ID", $"<{messageId}>");
        if (message.HtmlBody is not null)
        {
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));
        }

        using var client = new SmtpClient(settings.Host, settings.Port) { Timeout = (int)settings.Timeout.TotalMilliseconds };
        await client.SendMailAsync(mail, cancellationToken);
        return new EmailSent(Name, messageId);
    }
}
