using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Traffic;

/// <summary>The traffic of one tenant, or of one company of a tenant, in one closed second (D343, D344).</summary>
[Equatable]
public sealed partial record TrafficSecond
{
    /// <summary>The tenant, or null for the traffic with no tenant.</summary>
    public required string? Tenant { get; init; }

    /// <summary>The company, or null for the traffic of the whole tenant.</summary>
    public required string? Company { get; init; }

    /// <summary>The start of the second.</summary>
    public required DateTime SecondUtc { get; init; }

    /// <summary>The received events. Only the second of a whole tenant has them.</summary>
    [SequenceEquality]
    public required IReadOnlyList<ReceivedTraffic> Received { get; init; }

    /// <summary>The tries of the outgoing messages.</summary>
    [SequenceEquality]
    public required IReadOnlyList<OutgoingTraffic> Outgoing { get; init; }
}

/// <summary>The received events of one message type in one second.</summary>
public sealed record ReceivedTraffic
{
    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>True for the test events.</summary>
    public required bool Test { get; init; }

    /// <summary>The events that the inbox loop completed.</summary>
    public required long Processed { get; init; }

    /// <summary>The failed tries of the events.</summary>
    public required long FailedTries { get; init; }
}

/// <summary>The tries of one message type, channel, and outcome in one second.</summary>
public sealed record OutgoingTraffic
{
    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>The channel.</summary>
    public required string Channel { get; init; }

    /// <summary>
    /// The outcome of the tries, for example <see cref="PublishOutcome.Succeeded"/> or <see
    /// cref="PublishOutcome.Suppressed"/>.
    /// </summary>
    public required PublishOutcome Outcome { get; init; }

    /// <summary>True for the tries of test messages.</summary>
    public required bool Test { get; init; }

    /// <summary>The tries.</summary>
    public required long Tries { get; init; }
}

/// <summary>A tenant that a caller of <see cref="ITrafficQueries"/> may watch, with its companies (D344).</summary>
[Equatable]
public sealed partial record TrafficScope
{
    /// <summary>The tenant, or null for the traffic with no tenant.</summary>
    public required string? Tenant { get; init; }

    /// <summary>True when the caller may watch all traffic of the tenant.</summary>
    public required bool CanWatchTenant { get; init; }

    /// <summary>The companies of the tenant that the caller may watch.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> Companies { get; init; }
}
