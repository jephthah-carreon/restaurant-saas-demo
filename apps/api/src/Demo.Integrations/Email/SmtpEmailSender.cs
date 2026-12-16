using System.Net.Mail;
using System.Net.Mime;
using Demo.Platform.Email;
using Microsoft.Extensions.Options;

namespace Demo.Integrations.Email;

/// <summary>Settings from <c>Email:Smtp</c>: the Mailpit catcher locally and in CI.</summary>
public sealed class SmtpOptions
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 1025;

    public string From { get; set; } = "Demo <no-reply@demo.localhost>";

    public static bool IsValid(SmtpOptions options) =>
        options is { Port: >= 1 and <= 65535 } && !string.IsNullOrWhiteSpace(options.Host) && MailAddress.TryCreate(options.From, out _);
}

/// <summary>
/// Sends over plain SMTP to Mailpit (D19.2 (3)), which catches everything and lets tests read it back. Not for a real
/// provider: that gets its own sender over the provider's API.
/// </summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public const string SenderName = "mailpit";

    public string Name => SenderName;

    public async Task<string> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        var messageId = $"<{Guid.NewGuid():N}@demo.localhost>";
        using var mail = new MailMessage(new MailAddress(settings.From), new MailAddress(message.To))
        {
            Subject = message.Subject,
            Body = message.TextBody,
        };
        mail.Headers.Add("Message-ID", messageId);
        if (message.HtmlBody is not null)
        {
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, null, MediaTypeNames.Text.Html));
        }

        using var client = new SmtpClient(settings.Host, settings.Port);
        await client.SendMailAsync(mail, cancellationToken);
        return messageId;
    }
}
