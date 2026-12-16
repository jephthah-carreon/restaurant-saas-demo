using Demo.Data;
using Demo.Platform.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Deletes outbox messages handled a week ago, emails sent or failed a week ago (their bodies hold links and personal
/// data), password-reset links a day after they expire, and webhook records past every provider's redelivery window.
/// </summary>
public sealed partial class MessagingRetentionJob(DemoDbContext db, TimeProvider timeProvider, ILogger<MessagingRetentionJob> logger) : IJob
{
    public static readonly TimeSpan ProcessedMessagesKept = TimeSpan.FromDays(7);

    public static readonly TimeSpan FinishedEmailsKept = TimeSpan.FromDays(7);

    public static readonly TimeSpan ExpiredResetsKept = TimeSpan.FromDays(1);

    /// <summary>Well past the longest redelivery window (Stripe retries for up to three days).</summary>
    public static readonly TimeSpan WebhooksKept = TimeSpan.FromDays(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var messages = await db.OutboxMessages
            .Where(message => message.ProcessedAtUtc < now - ProcessedMessagesKept)
            .ExecuteDeleteAsync(cancellationToken);
        var emails = await db.OutgoingEmails
            .IgnoreTenantFilter()
            .Where(email => email.Status != EmailStatus.Pending && email.CreatedAtUtc < now - FinishedEmailsKept)
            .ExecuteDeleteAsync(cancellationToken);
        var resets = await db.PasswordResets
            .IgnoreTenantFilter()
            .Where(reset => reset.ExpiresAtUtc < now - ExpiredResetsKept)
            .ExecuteDeleteAsync(cancellationToken);
        var webhooks = await db.ProcessedWebhooks
            .Where(webhook => webhook.ReceivedAtUtc < now - WebhooksKept)
            .ExecuteDeleteAsync(cancellationToken);

        LogDeleted(logger, messages, emails, resets, webhooks);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Messages} handled outbox messages, {Emails} finished emails, {Resets} expired reset links and {Webhooks} webhook records")]
    private static partial void LogDeleted(ILogger logger, int messages, int emails, int resets, int webhooks);
}
