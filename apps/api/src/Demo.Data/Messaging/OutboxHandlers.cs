using System.Text.Json;
using Demo.Platform.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data.Messaging;

/// <summary>One registered handler: the message type it serves, and how to call it with a stored payload.</summary>
public sealed record OutboxHandlerRegistration(string MessageType, Func<IServiceProvider, string, CancellationToken, Task> Handle);

public static class OutboxHandlerExtensions
{
    /// <summary>Registers the handler for <typeparamref name="TMessage"/>; the host that registers it is the one that runs it.</summary>
    public static IServiceCollection AddOutboxHandler<TMessage, THandler>(this IServiceCollection services)
        where TMessage : IOutboxMessage
        where THandler : class, IOutboxHandler<TMessage>
    {
        services.AddScoped<IOutboxHandler<TMessage>, THandler>();
        services.AddSingleton(new OutboxHandlerRegistration(TMessage.MessageType, (provider, payload, cancellationToken) =>
            provider.GetRequiredService<IOutboxHandler<TMessage>>().HandleAsync(
                JsonSerializer.Deserialize<TMessage>(payload, Outbox.Json)
                    ?? throw new JsonException($"The {TMessage.MessageType} payload is empty."),
                cancellationToken)));
        return services;
    }
}
