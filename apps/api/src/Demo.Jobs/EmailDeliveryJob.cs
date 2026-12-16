using Demo.Data;
using Demo.Platform.Email;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Sends every tenant's due email (D7.4 (1), D19.2 (6)): demo mail through the in-app outbox, the rest through the
/// configured sender. A failure is retried with growing waits and marked failed after <see cref="MaxAttempts"/>. Each
/// email is updated in a scope of its own tenant, since tenant rows are only ever written in their tenant.
/// </summary>
public sealed partial class EmailDeliveryJob(
    DemoDbContext db,
    IServiceScopeFactory scopes,
    IEmailSender sender,
    [FromKeyedServices(EmailSenders.InApp)] IEmailSender inApp,
    TimeProvider timeProvider,
    ILogger<EmailDeliveryJob> logger) : IJob
{
    public const int MaxAttempts = 8;
    public const int BatchSize = 50;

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

        foreach (var item in due)
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(item.TenantId);
            var tenantDb = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            var email = await tenantDb.OutgoingEmails.SingleAsync(row => row.Id == item.Id, cancellationToken);
            await SendAsync(email, cancellationToken);
            await tenantDb.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        var message = email.ToMessage();
        var chosen = EmailSenders.StaysInApp(message) ? inApp : sender;
        try
        {
            email.ProviderMessageId = await chosen.SendAsync(message, cancellationToken);
            email.Sender = chosen.Name;
            email.Status = EmailStatus.Sent;
            email.SentAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            email.LastError = null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Failed(email, chosen, exception);
        }
    }

    private void Failed(OutgoingEmail email, IEmailSender chosen, Exception exception)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        email.Attempts++;
        email.Sender = chosen.Name;
        var error = $"{exception.GetType().Name}: {exception.Message}";
        email.LastError = error.Length <= OutgoingEmail.MaxErrorLength ? error : error[..OutgoingEmail.MaxErrorLength];
        if (email.Attempts >= MaxAttempts)
        {
            email.Status = EmailStatus.Failed;
            LogGaveUp(logger, exception, email.Id, email.Attempts);
            return;
        }

        email.NextAttemptAtUtc = now + WaitAfter(email.Attempts);
        LogFailed(logger, exception, email.Id, email.Attempts);
    }

    /// <summary>30 s, 1 min, 2 min … at most an hour.</summary>
    public static TimeSpan WaitAfter(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(_firstWait.TotalSeconds * Math.Pow(2, attempts - 1), _longestWait.TotalSeconds));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email {Id} failed on attempt {Attempts}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid id, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email {Id} given up after {Attempts} attempts")]
    private static partial void LogGaveUp(ILogger logger, Exception exception, Guid id, int attempts);
}
