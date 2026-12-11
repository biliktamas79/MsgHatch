using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The registration of the message type <typeparamref name="TEvent"/> with its channel registrations (section 4.3).</summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MessageRegistration<TEvent>(MessageType type, int version) : IMessageHandler
{
    private const int _schemaVersion = 1;

    private readonly List<IChannelRegistration<TEvent>> _channels = [];
    private readonly Dictionary<int, Func<ReceivedMessage, TEvent>> _upgrades = [];
    private readonly List<(Type Payload, Type? Loader)> _loaders = [];

    public MessageType Type { get; } = type;

    public int Version { get; } = version;

    public Func<IServiceProvider, TenantKey, IMessageRouter<TEvent>>? RouterFactory { get; set; }

    public MessageTypeDescriptor Descriptor =>
        new(Type, typeof(TEvent), [.. _channels.Select(static channel => channel.Channel).Distinct()]);

    public IEnumerable<IEnvelopeUpgrade> EnvelopeUpgrades => _channels;

    public void AddChannel(IChannelRegistration<TEvent> channel) => _channels.Add(channel);

    public void AddUpgrade(int fromVersion, Func<ReceivedMessage, TEvent> upgrade) => _upgrades.Add(fromVersion, upgrade);

    /// <summary>Records a payload loader. A factory has no loader type, so each factory counts as one more loader.</summary>
    /// <returns>False when the same loader type is already registered for the payload type (D135).</returns>
    public bool TryAddLoader(Type payload, Type? loader)
    {
        if (loader is not null && _loaders.Contains((payload, loader)))
        {
            return false;
        }

        _loaders.Add((payload, loader));
        return true;
    }

    /// <summary>The breaks of the rules of D135: one registration for each channel, one envelope type for each registration, and one loader for each payload type.</summary>
    public IEnumerable<string> RegistrationFailures() =>
    [
        .. _channels.GroupBy(static channel => channel.Channel).Where(static group => group.Count() > 1)
            .Select(group => $"The message type {Type.Name} must have at most one registration on each channel (D135). It has {group.Count()} on the channel {group.Key.Name}."),
        .. _channels.GroupBy(static channel => channel.EnvelopeType).Where(static group => group.Count() > 1)
            .Select(group => $"The message type {Type.Name} must have at most one channel registration with each envelope type (D135). It has {group.Count()} with the envelope type {group.Key.Name}."),
        .. _loaders.GroupBy(static loader => loader.Payload).Where(static group => group.Count() > 1)
            .Select(group => $"The payload type {group.Key.Name} of the message type {Type.Name} must have one loader (D135). It has {group.Count()}."),
    ];

    public ValueTask<FailureOr<NotificationResult>> ProcessAsync(
        ReceivedMessage message, IServiceProvider scopedServices, CancellationToken ct)
    {
        var current = Upgrade(message);
        return current.IsFailure
            ? ValueTask.FromResult<FailureOr<NotificationResult>>(current.Failure)
            : scopedServices.GetRequiredService<NotificationPipeline>().ProcessReceivedAsync(this, current.Value, ct);
    }

    private FailureOr<ReceivedMessage<TEvent>> Upgrade(ReceivedMessage message) => message.ContentVersion switch
    {
        var version when version == Version && message is ReceivedMessage<TEvent> current => current,
        var version when _upgrades.TryGetValue(version, out var upgrade) => new ReceivedMessage<TEvent>(
            message.SchemaVersion, message.Delivery, message.Tenant, message.Type, Version, message.Flags, message.TraceParent,
            upgrade(message)),
        var version => new Failure(FailureTypes.UnsupportedVersion, $"The message type {Type.Name} has no upgrade from version {version} to the current version {Version}. Register one with WithUpgrade of the message registration."),
    };

    public IChannelRegistration<TEvent>? FindChannel(ChannelId channel)
    {
        foreach (var registration in _channels)
        {
            if (registration.Channel == channel)
            {
                return registration;
            }
        }

        return null;
    }

    public ReceivedMessage<TEvent> Receive(
        TEvent domainEvent, MessageContext context, DateTime nowUtc, int maxTryCount, string? traceParent) =>
        new(
            _schemaVersion,
            new DeliveryState
            {
                Id = context.MessageId,
                Status = DeliveryStatus.Pending,
                TryCount = 0,
                MaxTryCount = maxTryCount,
                CreatedAtUtc = nowUtc,
                LastTryAtUtc = null,
                NextTryAtUtc = nowUtc,
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = null,
            },
            context.Tenant, Type, Version, context.Flags, traceParent, domainEvent);

    public string? RouterFailure(IServiceProvider scopedServices)
    {
        try
        {
            return scopedServices.GetKeyedService<IMessageRouter<TEvent>>(TenantKey.None) is null
                ? $"The message type {Type.Name} has no router. Select one with WithRouter or UseRouter."
                : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return $"The router of the message type {Type.Name} does not resolve: {exception.Message}";
        }
    }

    public IMessageRouter<TEvent>? CreateRouter(IServiceProvider tenantServices, TenantKey key, IOpenRouterFactory? openRouterFactory) =>
        RouterFactory is not null ? RouterFactory(tenantServices, key) : openRouterFactory?.Create<TEvent>(tenantServices, key);
}
