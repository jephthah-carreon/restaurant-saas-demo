using Demo.Platform.Email;

namespace Demo.Data.Email;

/// <inheritdoc cref="IEmailOutbox"/>
internal sealed class EmailOutbox(DemoDbContext db, TimeProvider timeProvider) : IEmailOutbox
{
    public void Enqueue(EmailMessage message, Guid? orderId)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.To);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Subject);
        Within(message.To, OutgoingEmail.MaxToLength, nameof(message.To));
        Within(message.Subject, OutgoingEmail.MaxSubjectLength, nameof(message.Subject));
        if (EmailSenders.PlainAddress(message.To) is null)
        {
            throw Refused(nameof(message.To), "The recipient must be one plain email address.");
        }

        if (message.Subject.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            throw Refused(nameof(message.Subject), "The subject must be one line.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.OutgoingEmails.Add(new OutgoingEmail
        {
            Id = SequentialIds.New(),
            OrderId = orderId,
            To = message.To,
            Subject = message.Subject,
            TextBody = message.TextBody,
            HtmlBody = message.HtmlBody,
            Demo = message.Demo,
            CreatedAtUtc = now,
            NextAttemptAtUtc = now,
        });
    }

    private static ArgumentException Refused(string name, string reason) => new(reason, name);

    private static void Within(string value, int length, string name)
    {
        if (value.Length > length)
        {
            throw new ArgumentException($"{name} is longer than {length} characters.", name);
        }
    }
}
