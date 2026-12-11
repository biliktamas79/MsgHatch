using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>
/// One <c>As&lt;Channel&gt;</c> registration of a message type (section 4.3). It gets the composer of its channel with the
/// tenant key of the event, calls it, and builds the outgoing messages (section 4.8, step 5).
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
/// <typeparam name="TEnvelope">The type of the channel envelope.</typeparam>
internal sealed class ChannelRegistration<TEvent, TEnvelope>(
    ChannelId channel, string contentType, int version, IReadOnlyDictionary<int, Func<object, TEnvelope>> upgrades)
    : IChannelRegistration<TEvent>
    where TEnvelope : class
{
    private const int _schemaVersion = 1;

    public ChannelId Channel { get; } = channel;

    public DispatchTopic Topic { get; } = DispatchTopic.ForChannel(channel);

    public Type EnvelopeType => typeof(TEnvelope);

    public string ContentType { get; } = contentType;

    public int Version { get; } = version;

    public IReadOnlyDictionary<int, Func<object, TEnvelope>> Upgrades { get; } = upgrades;

    public async ValueTask<Failure?> ComposeAsync(
        IServiceProvider services, TenantKey key, ReceivedMessage<TEvent> received, ReadOnlyMemory<MessageRoute> routes,
        ReadOnlyMemory<int> positions, FailureOr<OutgoingMessage>[] outcomes, OutgoingDefaults defaults, CancellationToken ct)
    {
        var composer = services.GetRequiredKeyedService<IEnvelopeComposer<TEvent, TEnvelope>>(TenantKeyBoxes.Of(key));
        var envelopes = await composer.ComposeAsync(received, routes, ct);
        if (envelopes.IsFailure)
        {
            return envelopes.Failure;
        }

        if (envelopes.Value.Count != routes.Length)
        {
            return new Failure(
                FailureTypes.ValidationFailed, $"The composer of {ContentType} must give one envelope for each route. It gave {envelopes.Value.Count} envelopes for {routes.Length} routes.");
        }

        var retry = defaults.RetryOptions.Get(ContentType);
        var routeSpan = routes.Span;
        var positionSpan = positions.Span;
        for (var index = 0; index < routeSpan.Length; index++)
        {
            outcomes[positionSpan.IsEmpty ? index : positionSpan[index]] =
                ToMessage(received, routeSpan[index], envelopes.Value[index], retry, defaults);
        }

        return null;
    }

    public FailureOr<OutgoingMessage> Upgrade(OutgoingMessage message) => message.ContentVersion switch
    {
        var version when version == Version => message,
        var version when Upgrades.TryGetValue(version, out var upgrade) => Upgraded(message, upgrade(message.Content)),
        var version => new Failure(FailureTypes.UnsupportedVersion, $"The content type {ContentType} has no upgrade from version {version} to the current version {Version}. Register one with WithUpgrade of the channel registration."),
    };

    private OutgoingMessage<TEnvelope> Upgraded(OutgoingMessage old, TEnvelope envelope) =>
        new(
            old.SchemaVersion, old.Delivery, old.SourceMessageId, old.Tenant, old.Type, old.Channel, old.Target, old.ContentType,
            Version, old.Flags, old.TraceParent, old.Trace, envelope);

    private FailureOr<OutgoingMessage> ToMessage(
        ReceivedMessage<TEvent> received, MessageRoute route, FailureOr<TEnvelope> envelope, RetryOptions retry,
        OutgoingDefaults defaults)
    {
        if (envelope.IsFailure)
        {
            return envelope.Failure;
        }

        if (envelope.Value is null)
        {
            return new Failure(FailureTypes.ValidationFailed, $"The composer of {ContentType} must give an envelope or an error for each route. It gave null for a route.");
        }

        var id = DeterministicId.Create(received.Delivery.Id, received.Tenant, route.Target, Channel);
        var delivery = new DeliveryState
        {
            Id = id,
            Status = DeliveryStatus.Pending,
            TryCount = 0,
            MaxTryCount = retry.MaxTryCount,
            CreatedAtUtc = defaults.NowUtc,
            LastTryAtUtc = null,
            NextTryAtUtc = defaults.NowUtc,
            LeaseUntilUtc = null,
            ExpiresAtUtc = received.Delivery.CreatedAtUtc + retry.Expiry,
            LastError = null,
        };
        return new OutgoingMessage<TEnvelope>(
            _schemaVersion, delivery, received.Delivery.Id, received.Tenant, received.Type, Channel, route.Target, ContentType,
            Version, received.Flags, defaults.TraceParent, route.Trace, envelope.Value);
    }
}
