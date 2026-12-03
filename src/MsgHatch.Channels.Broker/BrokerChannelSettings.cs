using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Broker;

/// <summary>The settings of a broker route.</summary>
/// <param name="Headers">
/// The headers that each broker message of the route carries, or null for none. A name never starts with
/// <c>msghatch-</c>, because the library uses these names.
/// </param>
[Equatable]
public sealed partial record BrokerChannelSettings([property: EqualityComparer(typeof(ReadOnlyDictionaryComparer<string, string>))] IReadOnlyDictionary<string, string>? Headers = null) : ChannelSettings;
