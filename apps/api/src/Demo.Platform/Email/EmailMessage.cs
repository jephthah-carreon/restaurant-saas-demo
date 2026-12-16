namespace Demo.Platform.Email;

/// <summary>An email to send. <paramref name="Demo"/> marks mail for a demo persona or visitor, which never leaves the app.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string? HtmlBody = null, bool Demo = false);

/// <summary>
/// The email outbox (D7.4 (1)): the message is saved with the scope's next save, in the same transaction as the change that
/// caused it, and the worker sends it.
/// </summary>
public interface IEmailOutbox
{
    void Enqueue(EmailMessage message);
}

/// <summary>
/// Sends one email (D19.2 (3)). The in-app outbox keeps it in the app; Mailpit catches it locally and in CI; a real
/// provider comes later. Registered by the hosts from <c>Email:Provider</c>.
/// </summary>
public interface IEmailSender
{
    /// <summary>Recorded on the email as the sender that handled it, such as <c>in-app</c> or <c>mailpit</c>.</summary>
    string Name { get; }

    /// <summary>Sends the message and returns the sender's id for it.</summary>
    Task<string> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public static class EmailSenders
{
    /// <summary>The service key of the in-app outbox sender, which demo mail always uses.</summary>
    public const string InApp = "in-app";

    /// <summary>Seeded and demo addresses (D7.4 (6)); mail to them never leaves the app, whatever the provider.</summary>
    public const string DemoDomain = "@example.test";

    /// <summary>Whether the message must stay in the app.</summary>
    public static bool StaysInApp(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Demo || message.To.EndsWith(DemoDomain, StringComparison.OrdinalIgnoreCase);
    }
}
