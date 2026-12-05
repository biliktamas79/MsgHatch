using MassTransit;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;
using MsgHatch.Domain.Pipeline;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>
/// The MassTransit consumer of one message type (D417). MassTransit resolves it from the DI scope of each message, so
/// <see cref="INotificationService"/> and the router get the scope of the message.
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MassTransitEventConsumer<TEvent>(INotificationService notifications) : IConsumer<TEvent>
    where TEvent : class
{
    public async Task Consume(ConsumeContext<TEvent> context) =>
        _ = await notifications.ProcessAsync(context.Message, new MessageContext(context.MessageId ?? Guid.Empty), context.CancellationToken);
}
