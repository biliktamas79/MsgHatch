using System.Collections.Concurrent;
using System.Threading.Channels;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// The reads of a doubled cache, which a test ends one at a time in the order of their start. A read counts its start,
/// waits until the test ends it, also after a cancel of its token, and then throws
/// <see cref="OperationCanceledException"/> for a cancelled token, or else gives a miss. The end runs the code after the
/// read at once, in the call of <see cref="EndNext"/>.
/// </summary>
public sealed class CacheReadGate
{
    private readonly ConcurrentQueue<TaskCompletionSource> _open = new();
    private readonly Channel<bool> _started = Channel.CreateUnbounded<bool>();
    private int _ended;

    /// <summary>The count of the reads that ended.</summary>
    public int Ended => Volatile.Read(ref _ended);

    /// <summary>One read of the doubled cache.</summary>
    /// <typeparam name="T">The result of the read. Its default is a miss.</typeparam>
    /// <param name="ct">The token of the read.</param>
    /// <returns>A miss.</returns>
    public async Task<T> ReadAsync<T>(CancellationToken ct)
    {
        var end = new TaskCompletionSource();
        _open.Enqueue(end);
        _started.Writer.TryWrite(true);
        await end.Task;
        Interlocked.Increment(ref _ended);
        ct.ThrowIfCancellationRequested();
        return default!;
    }

    /// <summary>Waits until <paramref name="count"/> reads started.</summary>
    public async Task WaitForStartsAsync(int count, CancellationToken ct)
    {
        for (var read = 0; read < count; read++)
        {
            await _started.Reader.ReadAsync(ct);
        }
    }

    /// <summary>Ends the oldest read that did not end yet.</summary>
    public void EndNext()
    {
        if (!_open.TryDequeue(out var end))
        {
            throw new InvalidOperationException("No read is open.");
        }

        end.SetResult();
    }
}
