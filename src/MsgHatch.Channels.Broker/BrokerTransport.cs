using System.Text.Json.Serialization.Metadata;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Channels.Broker;

/// <summary>
/// The transport of the broker channel (D129). It gives the payload of each <see cref="IBrokerEnvelope"/> to
/// <see cref="IBrokerClient"/>, with the headers of the envelope and the headers of the library: <c>msghatch-id</c> with
/// the outgoing message id, so that a receiver can find duplicates, <c>msghatch-tenant</c> for a message of a tenant,
/// <c>msghatch-test</c> for a test message, and <c>msghatch-redirect</c> for a redirect (section 4.8). A header of the
/// library wins over a header of the envelope with the same name. It also gives the content type of the message, and the
/// JSON type information of the run-time type of the payload from the JSON options of the envelope in the content type
/// registry (D299). A message with no entry, or a payload type that the options do not know, gives
/// <see cref="FailureTypes.ValidationFailed"/> with no publish.
/// </summary>
/// <param name="client">The broker client.</param>
/// <param name="registry">The content type registry, which gives the JSON options of each envelope (D299).</param>
internal sealed class BrokerTransport(IBrokerClient client, IContentTypeRegistry registry) : ITransport
{
    /// <inheritdoc />
    public ChannelId Channel => BrokerChannel.Id;

    /// <inheritdoc />
    public ValueTask<FailureOr<PublishReceipt>> SendAsync(OutgoingMessage message, string? redirectTo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Content is not IBrokerEnvelope envelope)
        {
            return Invalid($"The content of a broker message must be an {nameof(IBrokerEnvelope)}. It is {message.Content?.GetType().Name ?? "null"}.");
        }

        if (PayloadJsonOf(message, envelope.Payload) is not { } payloadJson)
        {
            return Invalid(
                $"The content type {message.ContentType} version {message.ContentVersion} must have a registration whose JSON options know the payload type {envelope.Payload.GetType().Name} (D299). It has no registration, or its JSON options have no type information of that type.");
        }

        return client.PublishAsync(
            new BrokerPublish
            {
                MessageId = message.Delivery.Id,
                Tenant = message.Tenant,
                ContentType = message.ContentType,
                Payload = envelope.Payload,
                PayloadJson = payloadJson,
                Headers = HeadersOf(message, envelope, redirectTo),
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => client.CheckHealthAsync(ct);

    private JsonTypeInfo? PayloadJsonOf(OutgoingMessage message, object payload) =>
        registry.TryFind(message.ContentType, message.ContentVersion, out var entry)
        && entry.ContentJsonTypeInfo.Options.TryGetTypeInfo(payload.GetType(), out var payloadJson)
            ? payloadJson
            : null;

    private static ValueTask<FailureOr<PublishReceipt>> Invalid(string message) =>
        ValueTask.FromResult<FailureOr<PublishReceipt>>(new Failure(FailureTypes.ValidationFailed, message));

    private static Dictionary<string, string> HeadersOf(OutgoingMessage message, IBrokerEnvelope envelope, string? redirectTo)
    {
        var headers = envelope.Headers is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(envelope.Headers, StringComparer.Ordinal);
        headers["msghatch-id"] = message.Delivery.Id.ToString();
        if (message.Tenant is { } tenant)
        {
            headers["msghatch-tenant"] = tenant.Value;
        }

        if (message.Flags.HasFlag(MessageFlags.Test))
        {
            headers["msghatch-test"] = "true";
        }

        if (redirectTo is not null)
        {
            headers["msghatch-redirect"] = redirectTo;
        }

        return headers;
    }
}
