using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.SignalR;

/// <summary>
/// The composer of a SignalR registration (section 4.8, step 4). It loads the payloads of all routes with one call, and
/// puts each payload into a <see cref="SignalREnvelope{TPayload}"/> (D17, D135). A composer is a tenant service (D126),
/// so it gets the loader of its key.
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
/// <typeparam name="TPayload">The type of the template payload.</typeparam>
/// <param name="loader">The payload loader of the registration.</param>
internal sealed class SignalRComposer<TEvent, TPayload>(IPayloadLoader<TEvent, TPayload> loader)
    : IEnvelopeComposer<TEvent, SignalREnvelope<TPayload>>
    where TPayload : class
{
    /// <inheritdoc/>
    public async ValueTask<FailureOr<IReadOnlyList<FailureOr<SignalREnvelope<TPayload>>>>> ComposeAsync(
        ReceivedMessage<TEvent> message, ReadOnlyMemory<MessageRoute> routes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payloads = await loader.LoadAsync(message, routes, ct);
        if (payloads.IsFailure)
        {
            return payloads.Failure;
        }

        if (payloads.Value.Count != routes.Length)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The payload loader must give one payload for each route. It gave {payloads.Value.Count} payloads for {routes.Length} routes.");
        }

        return FailureOr<IReadOnlyList<FailureOr<SignalREnvelope<TPayload>>>>.ForValue([.. payloads.Value.Select(EnvelopeOf)]);
    }

    private static FailureOr<SignalREnvelope<TPayload>> EnvelopeOf(TPayload? payload) =>
        payload is null
            ? new Failure(FailureTypes.ValidationFailed, "The payload loader must give a payload for each route. It gave null for a route.")
            : new SignalREnvelope<TPayload>(payload);
}
