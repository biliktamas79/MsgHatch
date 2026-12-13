using System.Buffers;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The batch calls of the subscription cache backends (D553). HybridCache and FusionCache read and keep one key in one
/// call, so a batch runs the calls of its keys with at most <see cref="MaxCallsAtATime"/> at the same time. It awaits each
/// call that it started, also after a failure or a cancel, so no call uses the memory of the caller after the batch ends.
/// A call that throws gives the failure of its exception, and the batch gives the first failure in the order of the keys.
/// After a batch with a failed call, the batch starts no more calls (D572). After a cancel with no failure, it starts no
/// more calls, and gives the failure of the cancel. Each cache package compiles this
/// file.
/// </summary>
internal static class SubscriptionCacheBatch
{
    /// <summary>The most calls of one batch that run at the same time.</summary>
    public const int MaxCallsAtATime = 16;

    /// <summary>Reads each key, and writes its subscriptions, or null for a miss, at the position of the key.</summary>
    /// <exception cref="ArgumentException"><paramref name="found"/> does not have the length of <paramref name="keys"/>.</exception>
    public static ValueTask<Failure?> TryGetManyAsync(
        ReadOnlyMemory<string> keys,
        Memory<IReadOnlyList<Subscription>?> found,
        Func<string, CancellationToken, ValueTask<IReadOnlyList<Subscription>?>> read,
        Func<Exception, CancellationToken, Failure> failureOf,
        CancellationToken ct)
    {
        if (found.Length != keys.Length)
        {
            throw new ArgumentException($"found must have the length of keys, {keys.Length}. It is {found.Length}.", nameof(found));
        }

        return RunAsync(
            keys.Length,
            async (index, token) =>
            {
                try
                {
                    var subscriptions = await read(keys.Span[index], token);
                    found.Span[index] = subscriptions;
                    return null;
                }
                catch (Exception exception)
                {
                    return failureOf(exception, token);
                }
            },
            failureOf,
            ct);
    }

    /// <summary>Keeps each entry.</summary>
    public static ValueTask<Failure?> SetManyAsync(
        IReadOnlyList<SubscriptionCacheEntry> entries,
        Func<SubscriptionCacheEntry, CancellationToken, ValueTask> set,
        Func<Exception, CancellationToken, Failure> failureOf,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return RunAsync(
            entries.Count,
            async (index, token) =>
            {
                try
                {
                    await set(entries[index], token);
                    return null;
                }
                catch (Exception exception)
                {
                    return failureOf(exception, token);
                }
            },
            failureOf,
            ct);
    }

    private static async ValueTask<Failure?> RunAsync(
        int count, Func<int, CancellationToken, Task<Failure?>> callAt, Func<Exception, CancellationToken, Failure> failureOf, CancellationToken ct)
    {
        Failure? first = null;
        var started = 0;
        var running = ArrayPool<Task<Failure?>>.Shared.Rent(Math.Min(count, MaxCallsAtATime));
        try
        {
            while (started < count && first is null && !ct.IsCancellationRequested)
            {
                var size = Math.Min(MaxCallsAtATime, count - started);
                for (var offset = 0; offset < size; offset++)
                {
                    running[offset] = callAt(started + offset, ct);
                }

                started += size;
                for (var offset = 0; offset < size; offset++)
                {
                    var failure = await running[offset];
                    first ??= failure;
                }
            }
        }
        finally
        {
            ArrayPool<Task<Failure?>>.Shared.Return(running, clearArray: true);
        }

        return first ?? (started < count ? failureOf(new OperationCanceledException(ct), ct) : null);
    }
}
