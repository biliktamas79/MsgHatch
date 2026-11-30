using System.Collections.Concurrent;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace ExampleApp.Traffic;

/// <summary>
/// The traffic counts of each second (D337). The traffic wrappers add each count to the bucket of the second of the
/// count, and the stats publisher takes a second after it closed. An add reads the clock, finds its counter, and adds 1
/// with <see cref="Interlocked"/>: it never blocks, never calls a store, never throws, and allocates nothing once its
/// key has a counter in the bucket of its second.
/// </summary>
/// <param name="time">The clock of the seconds.</param>
public sealed class TrafficCounter(TimeProvider time)
{
    /// <summary>
    /// The buckets, reused by the second modulo their number. The publisher takes a second two seconds after its start,
    /// so 16 buckets let the publisher fall 14 seconds behind before a bucket serves a new second.
    /// </summary>
    public const int BucketCount = 16;

    private readonly SecondCounts[] _buckets = [.. Enumerable.Range(0, BucketCount).Select(static _ => new SecondCounts())];

    /// <summary>Counts one received message that the inbox loop completed.</summary>
    /// <param name="message">The received message.</param>
    public void AddProcessed(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        BucketOfNow().ReceivedOf(message).AddProcessed();
    }

    /// <summary>Counts one failed try of a received message.</summary>
    /// <param name="message">The received message.</param>
    public void AddFailedTry(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        BucketOfNow().ReceivedOf(message).AddFailedTry();
    }

    /// <summary>Counts one recorded try of an outgoing message.</summary>
    /// <param name="message">The outgoing message.</param>
    /// <param name="outcome">The outcome of the try.</param>
    public void AddTry(OutgoingMessage message, PublishOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(message);
        BucketOfNow().TriesOf(message, outcome).Add();
    }

    /// <summary>
    /// Takes the counts of a closed second, and resets them, so the bucket can serve the second that is
    /// <see cref="BucketCount"/> seconds later. Take a second only when no add of that second can still run.
    /// </summary>
    /// <param name="second">The second, in seconds since the Unix epoch.</param>
    /// <returns>The counts that are more than 0.</returns>
    public TrafficSnapshot Take(long second) => _buckets[IndexOf(second)].Take();

    private SecondCounts BucketOfNow() => _buckets[IndexOf(time.GetUtcNow().ToUnixTimeSeconds())];

    private static int IndexOf(long second) => (int)(second % BucketCount);

    private static bool IsTest(MessageFlags flags) => (flags & MessageFlags.Test) != 0;

    private sealed class SecondCounts
    {
        private readonly ConcurrentDictionary<ReceivedKey, ReceivedCounts> _received = new();
        private readonly ConcurrentDictionary<TryKey, TryCounter> _tries = new();

        public ReceivedCounts ReceivedOf(ReceivedMessage message)
        {
            var key = new ReceivedKey(TenantKey.For(message.Tenant), message.Type.Name, IsTest(message.Flags));
            return _received.TryGetValue(key, out var counts) ? counts : _received.GetOrAdd(key, static _ => new ReceivedCounts());
        }

        public TryCounter TriesOf(OutgoingMessage message, PublishOutcome outcome)
        {
            var key = new TryKey(
                TenantKey.For(message.Tenant), message.Target, message.Type.Name, message.Channel.Name, outcome, IsTest(message.Flags));
            return _tries.TryGetValue(key, out var counter) ? counter : _tries.GetOrAdd(key, static _ => new TryCounter());
        }

        /// <summary>
        /// Reads and resets each counter. A key that had no count since the last take drops out, so the memory does not
        /// grow with keys that are idle, and an active key keeps its counter, so its adds allocate nothing.
        /// </summary>
        public TrafficSnapshot Take()
        {
            List<ReceivedCount> received = [];
            foreach (var (key, counts) in _received)
            {
                var (processed, failedTries) = counts.TakeAndReset();
                if (processed + failedTries == 0)
                {
                    _received.TryRemove(key, out _);
                    continue;
                }

                received.Add(new ReceivedCount(key, processed, failedTries));
            }

            List<TriesCount> tries = [];
            foreach (var (key, counter) in _tries)
            {
                var count = counter.TakeAndReset();
                if (count == 0)
                {
                    _tries.TryRemove(key, out _);
                    continue;
                }

                tries.Add(new TriesCount(key, count));
            }

            return received.Count + tries.Count == 0 ? TrafficSnapshot.Empty : new TrafficSnapshot(received, tries);
        }
    }

    private sealed class ReceivedCounts
    {
        private long _processed;
        private long _failedTries;

        public void AddProcessed() => Interlocked.Increment(ref _processed);

        public void AddFailedTry() => Interlocked.Increment(ref _failedTries);

        public (long Processed, long FailedTries) TakeAndReset() => (Interlocked.Exchange(ref _processed, 0), Interlocked.Exchange(ref _failedTries, 0));
    }

    private sealed class TryCounter
    {
        private long _value;

        public void Add() => Interlocked.Increment(ref _value);

        public long TakeAndReset() => Interlocked.Exchange(ref _value, 0);
    }
}

/// <summary>The counts of one closed second.</summary>
/// <param name="Received">The counts of the received messages.</param>
/// <param name="Tries">The counts of the tries of the outgoing messages.</param>
public sealed record TrafficSnapshot(IReadOnlyList<ReceivedCount> Received, IReadOnlyList<TriesCount> Tries)
{
    /// <summary>A second with no count.</summary>
    public static TrafficSnapshot Empty { get; } = new([], []);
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

/// <summary>The counts of the received messages of one key in one second.</summary>
/// <param name="Key">The key.</param>
/// <param name="Processed">The completed messages.</param>
/// <param name="FailedTries">The failed tries.</param>
public readonly record struct ReceivedCount(ReceivedKey Key, long Processed, long FailedTries);

/// <summary>The count of the tries of one key in one second.</summary>
/// <param name="Key">The key.</param>
/// <param name="Tries">The tries.</param>
public readonly record struct TriesCount(TryKey Key, long Tries);
