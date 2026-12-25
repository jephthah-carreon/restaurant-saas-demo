using System.Net.Mail;

namespace Demo.Platform.Email;

/// <summary>An email to send. <paramref name="Demo"/> marks mail for a demo persona or visitor, which never leaves the app.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string? HtmlBody = null, bool Demo = false);

/// <summary>What a sender did with a message: who sent it and the sender's id for it.</summary>
public sealed record EmailSent(string Sender, string MessageId);

/// <summary>
/// The email outbox (D7.4 (1)): the message is saved with the scope's next save, in the same transaction as the change
/// that caused it, and the worker sends it.
/// </summary>
public interface IEmailOutbox
{
    /// <summary>
    /// Queues the message. The recipient must be one plain address, and the subject one line. One about a customer's order
    /// names it in <paramref name="orderId"/>, so that erasing the customer finds it.
    /// </summary>
    void Enqueue(EmailMessage message, Guid? orderId = null);
}

/// <summary>
/// Sends one email (D19.2 (3)). The in-app outbox keeps it in the app; Mailpit catches it locally and in CI; a real
/// provider comes later. The hosts register the one <c>Email:Provider</c> names behind a guard that keeps demo mail in
/// the app, so no caller can send demo mail out.
/// </summary>
public interface IEmailSender
{
    /// <summary>Recorded on the email as the sender that handled it, such as <c>in-app</c> or <c>mailpit</c>.</summary>
    string Name { get; }

    Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public static class EmailSenders
{
    /// <summary>The name of the in-app outbox sender, which demo mail always uses.</summary>
    public const string InApp = "in-app";

    /// <summary>Seeded and demo addresses are on this domain or its subdomains (D7.4 (6)); mail to them never leaves the app.</summary>
    public const string DemoDomain = "example.test";

    /// <summary>The recipient as one plain address (no display name, no list), or <see langword="null"/> when it isn't one.</summary>
    public static string? PlainAddress(string to) =>
        MailAddress.TryCreate(to, out var address) && address.DisplayName.Length == 0 && address.Address == to ? address.Address : null;

    /// <summary>Whether the message must stay in the app: demo mail, and anything that isn't plainly to another domain.</summary>
    public static bool StaysInApp(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Demo
            || !MailAddress.TryCreate(message.To, out var address)
            || IsDemoHost(address.Host.TrimEnd('.'));
    }

    private static bool IsDemoHost(string host) =>
        host.Equals(DemoDomain, StringComparison.OrdinalIgnoreCase)
        || host.EndsWith("." + DemoDomain, StringComparison.OrdinalIgnoreCase);
}
