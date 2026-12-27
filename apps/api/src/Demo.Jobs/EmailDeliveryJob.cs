using System.Net.Mail;
using Demo.Data;
using Demo.Platform.Email;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Sends every tenant's due email (D7.4 (1), D19.2 (6)) through the registered sender, which keeps demo mail in the app.
/// A failure is retried with growing waits and marked failed after <see cref="MaxAttempts"/>; a message that can never
/// be sent fails at once. Each email is updated in a scope of its own tenant, since tenant rows are only ever written in
/// their tenant.
/// </summary>
public sealed partial class EmailDeliveryJob(
    DemoDbContext db,
    IServiceScopeFactory scopes,
    IEmailSender sender,
    TimeProvider timeProvider,
    ILogger<EmailDeliveryJob> logger) : IJob
{
    public const int MaxAttempts = 8;
    public const int BatchSize = 50;

    /// <summary>How long one send may take before it counts as failed, so a stalled server can't hold the job.</summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _firstWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _longestWait = TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var due = await db.OutgoingEmails
            .IgnoreTenantFilter()
            .Where(email => email.Status == EmailStatus.Pending && email.NextAttemptAtUtc <= now)
            .OrderBy(email => email.NextAttemptAtUtc).ThenBy(email => email.Id)
            .Select(email => new { email.Id, email.TenantId })
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        var failures = new ItemFailures("Saving sent emails");
        foreach (var item in due)
        {
            try
            {
                await DeliverAsync(item.Id, item.TenantId, cancellationToken);
            }
            catch (Exception exception) when (exception is DbUpdateException || exception.IsLostRace())
            {
                LogSaveFailed(logger, exception, item.Id);
                // Lost to another change, such as its restaurant being cleared: nothing is wrong.
                if (!exception.IsLostRace())
                {
                    failures.Add(exception);
                }
            }
        }

        failures.ThrowIfAny();
    }

    private async Task DeliverAsync(Guid id, Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var tenantDb = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        if (await tenantDb.OutgoingEmails.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) is not { } email)
        {
            // A visitor's restaurant was cleared since the list was read.
            return;
        }

        if (email.Attempts >= MaxAttempts)
        {
            // Only when the result of the last attempt couldn't be saved.
            email.Status = EmailStatus.Failed;
            email.LastError ??= "The result of the last attempt couldn't be saved.";
            LogUnknownResult(logger, email.Id);
        }
        else
        {
            // Counted before it is sent: an email whose result can't be saved would otherwise go out again on every run.
            email.Attempts++;
            email.NextAttemptAtUtc = timeProvider.GetUtcNow().UtcDateTime + WaitAfter(email.Attempts);
            await tenantDb.SaveChangesAsync(cancellationToken);
            try
            {
                await SendAsync(email, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The worker is stopping. An attempt cut off isn't one that failed.
                email.Attempts--;
                email.NextAttemptAtUtc = timeProvider.GetUtcNow().UtcDateTime;
                await tenantDb.SaveChangesAsync(CancellationToken.None);
                throw;
            }
        }

        await tenantDb.SaveChangesAsync(CancellationToken.None);
    }

    private async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(SendTimeout);
            var sent = await sender.SendAsync(email.ToMessage(), timeout.Token);
            email.Sender = sent.Sender;
            email.ProviderMessageId = sent.MessageId;
            email.Status = EmailStatus.Sent;
            email.SentAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            email.LastError = null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Failed(email, exception);
        }
    }

    private void Failed(OutgoingEmail email, Exception exception)
    {
        var error = $"{exception.GetType().Name}: {exception.Message}";
        email.LastError = error.Length <= OutgoingEmail.MaxErrorLength ? error : error[..OutgoingEmail.MaxErrorLength];
        if (email.Attempts >= MaxAttempts || IsPermanent(exception))
        {
            email.Status = EmailStatus.Failed;
            LogGaveUp(logger, exception, email.Id, email.Attempts);
            return;
        }

        email.NextAttemptAtUtc = timeProvider.GetUtcNow().UtcDateTime + WaitAfter(email.Attempts);
        LogFailed(logger, exception, email.Id, email.Attempts);
    }

    /// <summary>
    /// A message that can never be sent as written, or a recipient the mail server refused for good (a 5xx reply for that
    /// address). Other SMTP failures, 5xx included, may be the sender's own settings, so they are retried.
    /// </summary>
    public static bool IsPermanent(Exception exception) =>
        exception is FormatException or ArgumentException
            or SmtpFailedRecipientException { StatusCode: >= (SmtpStatusCode)500 and < (SmtpStatusCode)600 };

    /// <summary>30 s, 1 min, 2 min … at most an hour.</summary>
    public static TimeSpan WaitAfter(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(_firstWait.TotalSeconds * Math.Pow(2, attempts - 1), _longestWait.TotalSeconds));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email {Id} failed on attempt {Attempts}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid id, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email {Id} given up after {Attempts} attempts")]
    private static partial void LogGaveUp(ILogger logger, Exception exception, Guid id, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email {Id} given up: the result of its last attempt couldn't be saved")]
    private static partial void LogUnknownResult(ILogger logger, Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "The row of email {Id} couldn't be saved; it will be tried again")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception, Guid id);
}
