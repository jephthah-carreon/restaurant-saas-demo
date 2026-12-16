using System.Diagnostics;
using System.Text.Json;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;

namespace Demo.Data.Messaging;

/// <inheritdoc cref="IOutbox"/>
internal sealed class Outbox(DemoDbContext db, ITenantContext tenant, TimeProvider timeProvider) : IOutbox
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Enqueue<TMessage>(TMessage message)
        where TMessage : IOutboxMessage
    {
        ArgumentNullException.ThrowIfNull(message);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = SequentialIds.New(),
            TenantId = tenant.TenantId,
            MessageType = TMessage.MessageType,
            Payload = JsonSerializer.Serialize(message, Json),
            CreatedAtUtc = now,
            NextAttemptAtUtc = now,
            TraceId = Activity.Current?.TraceId.ToHexString(),
        });
    }
}
