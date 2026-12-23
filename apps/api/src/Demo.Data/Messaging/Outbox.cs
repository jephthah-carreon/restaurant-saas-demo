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
        db.OutboxMessages.Add(Message(message, tenant.TenantId, timeProvider.GetUtcNow().UtcDateTime));
    }

    internal static OutboxMessage Message<TMessage>(TMessage message, Guid? tenantId, DateTime now)
        where TMessage : IOutboxMessage => new()
        {
            Id = SequentialIds.New(),
            TenantId = tenantId,
            MessageType = TMessage.MessageType,
            Payload = JsonSerializer.Serialize(message, Json),
            CreatedAtUtc = now,
            NextAttemptAtUtc = now,
            TraceId = Activity.Current?.TraceId.ToHexString(),
        };
}
