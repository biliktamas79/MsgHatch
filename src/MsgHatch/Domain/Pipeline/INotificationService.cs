using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Pipeline;

/// <summary>
/// The entry point of the events (section 4.8). A caller resolves it in its own DI scope, for example the scope of
/// an HTTP request or of a broker message. A caller must not await one returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Routes and composes one event, and stores its outgoing messages in the outbox of the tenant of the context.
    /// A failure of one route fails only that route. A failure of the router, of the outbox, or an outer error of a
    /// composer fails the event.
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <param name="domainEvent">The domain event.</param>
    /// <param name="context">The message id, the tenant, and the flags of the event (D115).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The counts, or the error. An unregistered event type gives <see cref="FailureTypes.NotFound"/>.</returns>
    ValueTask<FailureOr<NotificationResult>> ProcessAsync<TEvent>(TEvent domainEvent, MessageContext context, CancellationToken ct);

    /// <summary>
    /// Stores one event in the inbox of the tenant of the context (section 4.8, step 1). The inbox processor processes
    /// it later. The id of the context is the inbox id, so a second call with the same context stores nothing more.
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <param name="domainEvent">The domain event.</param>
    /// <param name="context">The message id, the tenant, and the flags of the event (D115).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The inbox id, or the error. An unregistered event type gives <see cref="FailureTypes.NotFound"/>.</returns>
    ValueTask<FailureOr<Guid>> AcceptAsync<TEvent>(TEvent domainEvent, MessageContext context, CancellationToken ct);

    /// <summary>
    /// Composes the outgoing messages of one event as a test message, and stores and sends nothing (D84, D100).
    /// The flags of the context get <see cref="MessageFlags.Test"/>.
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <param name="domainEvent">The domain event.</param>
    /// <param name="context">The message id, the tenant, and the flags of the event (D115).</param>
    /// <param name="routes">The routes to compose, or null for the routes of the router of the message type.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One result for each route, in the order of the routes, or the error of the event.</returns>
    ValueTask<FailureOr<IReadOnlyList<RouteResult>>> PreviewAsync<TEvent>(
        TEvent domainEvent, MessageContext context, IReadOnlyList<Routing.MessageRoute>? routes, CancellationToken ct);
}
