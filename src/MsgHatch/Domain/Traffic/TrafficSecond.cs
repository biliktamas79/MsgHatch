using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Traffic;

/// <summary>The traffic of one tenant, or of one company of a tenant, in one closed second (D343, D344).</summary>
/// <param name="Tenant">The tenant, or null for the traffic with no tenant.</param>
/// <param name="Company">The company, or null for the traffic of the whole tenant.</param>
/// <param name="SecondUtc">The start of the second.</param>
/// <param name="Received">The received events. Only the second of a whole tenant has them.</param>
/// <param name="Outgoing">The tries of the outgoing messages.</param>
[Equatable]
public sealed partial record TrafficSecond(
    string? Tenant,
    string? Company,
    DateTime SecondUtc,
    [property: SequenceEquality] IReadOnlyList<ReceivedTraffic> Received,
    [property: SequenceEquality] IReadOnlyList<OutgoingTraffic> Outgoing);

/// <summary>The received events of one message type in one second.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Test">True for the test events.</param>
/// <param name="Processed">The events that the inbox loop completed.</param>
/// <param name="FailedTries">The failed tries of the events.</param>
public sealed record ReceivedTraffic(string MessageType, bool Test, long Processed, long FailedTries);

/// <summary>The tries of one message type, channel, and outcome in one second.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Channel">The channel.</param>
/// <param name="Outcome">The outcome of the tries, for example <see cref="PublishOutcome.Succeeded"/> or <see cref="PublishOutcome.Suppressed"/>.</param>
/// <param name="Test">True for the tries of test messages.</param>
/// <param name="Tries">The tries.</param>
public sealed record OutgoingTraffic(string MessageType, string Channel, PublishOutcome Outcome, bool Test, long Tries);

/// <summary>A tenant that a caller of <see cref="ITrafficQueries"/> may watch, with its companies (D344).</summary>
/// <param name="Tenant">The tenant, or null for the traffic with no tenant.</param>
/// <param name="CanWatchTenant">True when the caller may watch all traffic of the tenant.</param>
/// <param name="Companies">The companies of the tenant that the caller may watch.</param>
[Equatable]
public sealed partial record TrafficScope(string? Tenant, bool CanWatchTenant, [property: SequenceEquality] IReadOnlyList<string> Companies);
