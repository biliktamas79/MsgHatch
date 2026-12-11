using System.Text.Json.Serialization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The traffic of one tenant, or of one company of a tenant, in one closed second: a message of the stream <c>Watch</c> of
/// the traffic hub (D343, D550), with the members and the JSON names of <see cref="TrafficSecond"/>.
/// </summary>
[Equatable]
public sealed partial record TrafficSecondResponse
{
    /// <summary>The tenant, or null for the traffic with no tenant.</summary>
    public required string? Tenant { get; init; }

    /// <summary>The company, or null for the traffic of the whole tenant.</summary>
    public required string? Company { get; init; }

    /// <summary>The start of the second.</summary>
    public required DateTime SecondUtc { get; init; }

    /// <summary>The received events. Only the second of a whole tenant has them.</summary>
    [SequenceEquality]
    public required IReadOnlyList<ReceivedTrafficBody> Received { get; init; }

    /// <summary>The tries of the outgoing messages.</summary>
    [SequenceEquality]
    public required IReadOnlyList<OutgoingTrafficBody> Outgoing { get; init; }

    /// <summary>Gives the body of a second (D228).</summary>
    /// <param name="second">The second.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The second is null.</exception>
    public static TrafficSecondResponse From(TrafficSecond second)
    {
        ArgumentNullException.ThrowIfNull(second);
        return new TrafficSecondResponse
        {
            Tenant = second.Tenant,
            Company = second.Company,
            SecondUtc = second.SecondUtc,
            Received = [.. second.Received.Select(ReceivedTrafficBody.From)],
            Outgoing = [.. second.Outgoing.Select(OutgoingTrafficBody.From)],
        };
    }

    /// <summary>
    /// Gives the second of the body. No list, or a null row of a list, gives <see cref="FailureTypes.SerializationFailed"/>
    /// (D228).
    /// </summary>
    /// <returns>The second, or an error.</returns>
    public FailureOr<TrafficSecond> ToSecond() =>
        Received is null || Outgoing is null || Received.Contains(null!) || Outgoing.Contains(null!)
            ? WireValues.Invalid("A second of the traffic hub must have a list of received rows and a list of outgoing rows, with no null row.")
            : new TrafficSecond
            {
                Tenant = Tenant,
                Company = Company,
                SecondUtc = SecondUtc,
                Received = [.. Received.Select(static row => row.ToTraffic())],
                Outgoing = [.. Outgoing.Select(static row => row.ToTraffic())],
            };
}

/// <summary>The received events of one message type in one second (D550), with the members of <see cref="ReceivedTraffic"/>.</summary>
public sealed record ReceivedTrafficBody
{
    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>True for the test events.</summary>
    public required bool Test { get; init; }

    /// <summary>The events that the inbox loop completed.</summary>
    public required long Processed { get; init; }

    /// <summary>The failed tries of the events.</summary>
    public required long FailedTries { get; init; }

    /// <summary>Gives the body of the received events (D228).</summary>
    /// <param name="traffic">The received events.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The received events are null.</exception>
    public static ReceivedTrafficBody From(ReceivedTraffic traffic)
    {
        ArgumentNullException.ThrowIfNull(traffic);
        return new ReceivedTrafficBody { MessageType = traffic.MessageType, Test = traffic.Test, Processed = traffic.Processed, FailedTries = traffic.FailedTries };
    }

    /// <summary>Gives the received events of the body.</summary>
    /// <returns>The received events.</returns>
    public ReceivedTraffic ToTraffic() => new() { MessageType = MessageType, Test = Test, Processed = Processed, FailedTries = FailedTries };
}

/// <summary>The tries of one message type, channel, and outcome in one second (D550), with the members of <see cref="OutgoingTraffic"/>.</summary>
public sealed record OutgoingTrafficBody
{
    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>The channel.</summary>
    public required string Channel { get; init; }

    /// <summary>
    /// The outcome of the tries, as its name. An outcome that the client does not know has the value -1 (D549). The member has
    /// its converter, so each host writes the name, also with the default JSON protocol of SignalR (D564).
    /// </summary>
    [JsonConverter(typeof(TolerantEnumConverter<PublishOutcome>))]
    public required PublishOutcome Outcome { get; init; }

    /// <summary>True for the tries of test messages.</summary>
    public required bool Test { get; init; }

    /// <summary>The tries.</summary>
    public required long Tries { get; init; }

    /// <summary>Gives the body of the tries (D228).</summary>
    /// <param name="traffic">The tries.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The tries are null.</exception>
    public static OutgoingTrafficBody From(OutgoingTraffic traffic)
    {
        ArgumentNullException.ThrowIfNull(traffic);
        return new OutgoingTrafficBody
        {
            MessageType = traffic.MessageType,
            Channel = traffic.Channel,
            Outcome = traffic.Outcome,
            Test = traffic.Test,
            Tries = traffic.Tries,
        };
    }

    /// <summary>Gives the tries of the body.</summary>
    /// <returns>The tries.</returns>
    public OutgoingTraffic ToTraffic() => new() { MessageType = MessageType, Channel = Channel, Outcome = Outcome, Test = Test, Tries = Tries };
}

/// <summary>
/// A tenant that the caller may watch, with its companies: an item of the answer of <c>GetScopes</c> of the traffic hub
/// (D344, D550), with the members of <see cref="TrafficScope"/>.
/// </summary>
[Equatable]
public sealed partial record TrafficScopeResponse
{
    /// <summary>The tenant, or null for the traffic with no tenant.</summary>
    public required string? Tenant { get; init; }

    /// <summary>True when the caller may watch all traffic of the tenant.</summary>
    public required bool CanWatchTenant { get; init; }

    /// <summary>The companies of the tenant that the caller may watch.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> Companies { get; init; }

    /// <summary>Gives the body of a scope (D228).</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The scope is null.</exception>
    public static TrafficScopeResponse From(TrafficScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new TrafficScopeResponse { Tenant = scope.Tenant, CanWatchTenant = scope.CanWatchTenant, Companies = [.. scope.Companies] };
    }

    /// <summary>Gives the scope of the body. No list of companies gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The scope, or an error.</returns>
    public FailureOr<TrafficScope> ToScope() =>
        Companies is null
            ? WireValues.Invalid("A scope of the traffic hub must have a list of companies, not null.")
            : new TrafficScope { Tenant = Tenant, CanWatchTenant = CanWatchTenant, Companies = [.. Companies] };
}
