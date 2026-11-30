using System.Collections.Concurrent;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace ExampleApp.Traffic;

/// <summary>
/// The traffic counts of the current second (D337). The traffic wrappers add to it, and the stats publisher takes it one
/// time each second. An add is one atomic increment in memory: it never blocks, never calls a store, and never throws.
/// </summary>
public sealed class TrafficCounter
{
    private TrafficBucket _current = new();

    /// <summary>Counts one received message that the inbox loop completed.</summary>
    /// <param name="message">The received message.</param>
    public void AddProcessed(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Volatile.Read(ref _current).ReceivedOf(message).AddProcessed();
    }

    /// <summary>Counts one failed try of a received message.</summary>
    /// <param name="message">The received message.</param>
    public void AddFailedTry(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Volatile.Read(ref _current).ReceivedOf(message).AddFailedTry();
    }

    /// <summary>Counts one recorded try of an outgoing message.</summary>
    /// <param name="message">The outgoing message.</param>
    /// <param name="outcome">The outcome of the try.</param>
    public void AddTry(OutgoingMessage message, PublishOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(message);
        Volatile.Read(ref _current).TriesOf(message, outcome).Add();
    }

    /// <summary>Gives the counts since the last take, and starts new counts.</summary>
    /// <returns>The counts since the last take.</returns>
    // ponytail: an add that read the bucket just before the take can land in it after the read, so a few counts of one second can get lost; read the taken bucket one tick later if exact counts matter
    public TrafficBucket Take() => Interlocked.Exchange(ref _current, new TrafficBucket());
}

/// <summary>The traffic counts of one second.</summary>
public sealed class TrafficBucket
{
    private readonly ConcurrentDictionary<ReceivedKey, ReceivedCounts> _received = new();
    private readonly ConcurrentDictionary<TryKey, TryCount> _tries = new();

    /// <summary>The counts of the received messages.</summary>
    public IEnumerable<KeyValuePair<ReceivedKey, ReceivedCounts>> Received => _received;

    /// <summary>The counts of the tries of the outgoing messages.</summary>
    public IEnumerable<KeyValuePair<TryKey, TryCount>> Tries => _tries;

    internal ReceivedCounts ReceivedOf(ReceivedMessage message) =>
        _received.GetOrAdd(new ReceivedKey(TenantKey.For(message.Tenant), message.Type.Name, IsTest(message.Flags)), static _ => new ReceivedCounts());

    internal TryCount TriesOf(OutgoingMessage message, PublishOutcome outcome) =>
        _tries.GetOrAdd(
            new TryKey(TenantKey.For(message.Tenant), message.Target, message.Type.Name, message.Channel.Name, outcome, IsTest(message.Flags)),
            static _ => new TryCount());

    private static bool IsTest(MessageFlags flags) => flags.HasFlag(MessageFlags.Test);
}

/// <summary>The key of the counts of the received messages.</summary>
/// <param name="Tenant">The tenant.</param>
/// <param name="MessageType">The name of the message type.</param>
/// <param name="Test">True for a test message.</param>
public readonly record struct ReceivedKey(TenantKey Tenant, string MessageType, bool Test);

/// <summary>The key of the count of the tries of the outgoing messages.</summary>
/// <param name="Tenant">The tenant.</param>
/// <param name="Target">The delivery target of the message.</param>
/// <param name="MessageType">The name of the message type.</param>
/// <param name="Channel">The name of the channel.</param>
/// <param name="Outcome">The outcome of the try.</param>
/// <param name="Test">True for a test message.</param>
public readonly record struct TryKey(
    TenantKey Tenant, DeliveryTarget Target, string MessageType, string Channel, PublishOutcome Outcome, bool Test);

/// <summary>The counts of the received messages of one key.</summary>
public sealed class ReceivedCounts
{
    private long _processed;
    private long _failedTries;

    /// <summary>The completed messages.</summary>
    public long Processed => Interlocked.Read(ref _processed);

    /// <summary>The failed tries.</summary>
    public long FailedTries => Interlocked.Read(ref _failedTries);

    internal void AddProcessed() => Interlocked.Increment(ref _processed);

    internal void AddFailedTry() => Interlocked.Increment(ref _failedTries);
}

/// <summary>The count of the tries of one key.</summary>
public sealed class TryCount
{
    private long _value;

    /// <summary>The tries.</summary>
    public long Value => Interlocked.Read(ref _value);

    internal void Add() => Interlocked.Increment(ref _value);
}
