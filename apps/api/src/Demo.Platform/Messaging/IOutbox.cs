namespace Demo.Platform.Messaging;

/// <summary>A message type for the outbox: its name is stored with each message and picks the handler.</summary>
public interface IOutboxMessage
{
    static abstract string MessageType { get; }
}

/// <summary>Adds messages to the outbox; they are saved with the scope's next save, in the same transaction.</summary>
public interface IOutbox
{
    void Enqueue<TMessage>(TMessage message)
        where TMessage : IOutboxMessage;
}

/// <summary>
/// Handles one outbox message type. It runs in the message's tenant with a system audit context, and may run more than
/// once (a retry after a crash), so it must be safe to repeat.
/// </summary>
public interface IOutboxHandler<in TMessage>
    where TMessage : IOutboxMessage
{
    Task HandleAsync(TMessage message, CancellationToken cancellationToken);
}
