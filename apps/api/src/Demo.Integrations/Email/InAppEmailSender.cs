using Demo.Platform.Email;

namespace Demo.Integrations.Email;

/// <summary>The in-app outbox (D7.4 (1)): the email stays in its row for the outbox page, and nothing leaves the app.</summary>
public sealed class InAppEmailSender : IEmailSender
{
    public string Name => EmailSenders.InApp;

    public Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(new EmailSent(Name, $"{EmailSenders.InApp}:{Guid.NewGuid():N}"));
}

/// <summary>Sends demo mail through the in-app outbox and the rest through the configured sender (D7.4 (6), D19.2 (5)).</summary>
public sealed class DemoMailGuard(IEmailSender configured, InAppEmailSender inApp) : IEmailSender
{
    public string Name => configured.Name;

    public Task<EmailSent> SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
        (EmailSenders.StaysInApp(message) ? inApp : configured).SendAsync(message, cancellationToken);
}
