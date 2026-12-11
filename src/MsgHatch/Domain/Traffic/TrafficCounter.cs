using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The traffic counts of each second (D343). The traffic wrappers add each count to the bucket of the second of the
/// count, and the monitor takes a second after it closed. An add reads the clock, finds its counter, and adds 1 with
/// <see cref="Interlocked"/>: it never blocks, never calls a store, never throws, and allocates nothing once its key has a
/// counter in the bucket of its second. When no take ran for <see cref="BucketCount"/> seconds, the counter adds no count
/// until the next take, and logs that one time, so the buckets do not grow in a process whose monitor does not run (B-5).
/// </summary>
internal sealed class TrafficCounter(TimeProvider time, ILogger<TrafficCounter> logger)
{
    /// <summary>
    /// The buckets, reused by the second modulo their number. The monitor takes a second two seconds after its start, so
    /// 16 buckets let the monitor fall 14 seconds behind before a bucket serves a new second.
    /// </summary>
    public const int BucketCount = 16;

    private readonly SecondCounts[] _buckets = [.. Enumerable.Range(0, BucketCount).Select(static _ => new SecondCounts())];
    private long _lastTakeSecond = time.GetUtcNow().ToUnixTimeSeconds();
    private int _stopped;

    public void AddProcessed(ReceivedMessage message) => BucketOfNow()?.ReceivedOf(message).AddProcessed();

    public void AddFailedTry(ReceivedMessage message) => BucketOfNow()?.ReceivedOf(message).AddFailedTry();

    public void AddTry(OutgoingMessage message, PublishOutcome outcome) => BucketOfNow()?.TriesOf(message, outcome).Add();

    /// <summary>True when the bucket of a second holds a counter.</summary>
    /// <param name="second">The second, in seconds since the Unix epoch.</param>
    public bool HasCounts(long second) => _buckets[IndexOf(second)].HasCounts;

    /// <summary>
    /// Takes the counts of a closed second, and resets them, so the bucket can serve the second that is
    /// <see cref="BucketCount"/> seconds later. Take a second only when no add of that second can still run.
    /// </summary>
    /// <param name="second">The second, in seconds since the Unix epoch.</param>
    /// <returns>The counts that are more than 0.</returns>
    public TrafficSnapshot Take(long second)
    {
        Volatile.Write(ref _lastTakeSecond, time.GetUtcNow().ToUnixTimeSeconds());
        Volatile.Write(ref _stopped, 0);
        return _buckets[IndexOf(second)].Take();
    }

    private SecondCounts? BucketOfNow()
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        if (now - Volatile.Read(ref _lastTakeSecond) < BucketCount)
        {
            return _buckets[IndexOf(now)];
        }

        if (Interlocked.Exchange(ref _stopped, 1) == 0)
        {
            logger.TrafficCountsStopped(BucketCount);
        }

        return null;
    }

    private static int IndexOf(long second) => (int)(second % BucketCount);

    private static bool IsTest(MessageFlags flags) => (flags & MessageFlags.Test) != 0;

    private sealed class SecondCounts
    {
        private readonly ConcurrentDictionary<ReceivedKey, ReceivedCounts> _received = new();
        private readonly ConcurrentDictionary<TryKey, TryCounter> _tries = new();

        public bool HasCounts => !_received.IsEmpty || !_tries.IsEmpty;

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
internal sealed record TrafficSnapshot(IReadOnlyList<ReceivedCount> Received, IReadOnlyList<TriesCount> Tries)
{
    public static TrafficSnapshot Empty { get; } = new([], []);
}

internal readonly record struct ReceivedKey(TenantKey Tenant, string MessageType, bool Test);

internal readonly record struct TryKey(
    TenantKey Tenant, DeliveryTarget Target, string MessageType, string Channel, PublishOutcome Outcome, bool Test);

internal readonly record struct ReceivedCount(ReceivedKey Key, long Processed, long FailedTries);

internal readonly record struct TriesCount(TryKey Key, long Tries);
