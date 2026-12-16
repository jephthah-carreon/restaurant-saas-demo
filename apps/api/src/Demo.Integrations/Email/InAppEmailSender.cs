using Demo.Platform.Email;

namespace Demo.Integrations.Email;

/// <summary>The in-app outbox (D7.4 (1)): the email stays in its row for the outbox page, and nothing leaves the app.</summary>
public sealed class InAppEmailSender : IEmailSender
{
    public string Name => EmailSenders.InApp;

    public Task<string> SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
        Task.FromResult($"{EmailSenders.InApp}:{Guid.NewGuid():N}");
}
