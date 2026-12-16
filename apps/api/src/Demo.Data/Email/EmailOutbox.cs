using Demo.Platform.Email;

namespace Demo.Data.Email;

/// <inheritdoc cref="IEmailOutbox"/>
internal sealed class EmailOutbox(DemoDbContext db, TimeProvider timeProvider) : IEmailOutbox
{
    public void Enqueue(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.To);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Subject);
        Within(message.To, OutgoingEmail.MaxToLength, nameof(message.To));
        Within(message.Subject, OutgoingEmail.MaxSubjectLength, nameof(message.Subject));

        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.OutgoingEmails.Add(new OutgoingEmail
        {
            Id = SequentialIds.New(),
            To = message.To,
            Subject = message.Subject,
            TextBody = message.TextBody,
            HtmlBody = message.HtmlBody,
            Demo = message.Demo,
            CreatedAtUtc = now,
            NextAttemptAtUtc = now,
        });
    }

    private static void Within(string value, int length, string name)
    {
        if (value.Length > length)
        {
            throw new ArgumentException($"{name} is longer than {length} characters.", name);
        }
    }
}
