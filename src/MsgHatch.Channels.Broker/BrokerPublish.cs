using System.Text.Json.Serialization.Metadata;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Channels.Broker;

/// <summary>One publish of a broker message, which the broker transport gives to <see cref="IBrokerClient"/> (section 4.6).</summary>
[Equatable]
public readonly partial record struct BrokerPublish
{
    /// <summary>The id of the outgoing message.</summary>
    public required Guid MessageId { get; init; }

    /// <summary>The tenant, or null for no tenant.</summary>
    public required TenantId? Tenant { get; init; }

    /// <summary>
    /// The content type of the outgoing message, for example <c>Broker:DEvent</c>. A direct client selects its destination
    /// with it (D299).
    /// </summary>
    public required string ContentType { get; init; }

    /// <summary>The payload, which the client publishes with its run-time type.</summary>
    public required object Payload { get; init; }

    /// <summary>
    /// The JSON type information of the run-time type of the payload, from the JSON options of the envelope. A direct client
    /// writes the payload with it (D299).
    /// </summary>
    public required JsonTypeInfo PayloadJson { get; init; }

    /// <summary>All headers of the message: the headers of the channel settings and the headers of the library.</summary>
    [EqualityComparer(typeof(ReadOnlyDictionaryComparer<string, string>))]
    public required IReadOnlyDictionary<string, string> Headers { get; init; }
}
