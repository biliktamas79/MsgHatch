using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Hybrid;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit.TestTypes;

/// <summary>One call of a <see cref="FakeHybridCache"/>.</summary>
/// <param name="Operation">The name of the method.</param>
/// <param name="Key">The key, or the tag of a remove by tag.</param>
/// <param name="Options">The entry options of the call.</param>
/// <param name="Tags">The tags of the call.</param>
/// <param name="Token">The token of the call.</param>
public sealed record FakeHybridCacheCall(string Operation, string Key, HybridCacheEntryOptions? Options, IReadOnlyList<string>? Tags, CancellationToken Token);

/// <summary>
/// A HybridCache that keeps each call, and that throws an exception or waits for a <see cref="CacheReadGate"/> in each
/// read. The subscription cache entry is an internal type, so a test replaces the HybridCache of the setup with this one.
/// </summary>
public sealed class FakeHybridCache : HybridCache
{
    private readonly ConcurrentQueue<FakeHybridCacheCall> _calls = new();
    private readonly Exception? _exception;
    private readonly CacheReadGate? _gate;
    private readonly int _onlyFailingCall;
    private int _started;

    /// <summary>Creates a cache whose each operation throws <paramref name="exception"/>.</summary>
    public FakeHybridCache(Exception exception) => _exception = exception;

    /// <summary>
    /// Creates a cache whose call with the number <paramref name="onlyFailingCall"/> in the order of the starts, counted from 1,
    /// throws <paramref name="exception"/>, and whose other calls succeed with no value.
    /// </summary>
    public FakeHybridCache(Exception exception, int onlyFailingCall)
    {
        _exception = exception;
        _onlyFailingCall = onlyFailingCall;
    }

    /// <summary>Creates a cache whose each read waits for <paramref name="gate"/>.</summary>
    public FakeHybridCache(CacheReadGate gate) => _gate = gate;

    /// <summary>The calls, in the order of their start.</summary>
    public IReadOnlyList<FakeHybridCacheCall> Calls => [.. _calls];

    /// <inheritdoc />
    public override ValueTask<T> GetOrCreateAsync<TState, T>(
        string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory, HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
    {
        var fails = Record(nameof(GetOrCreateAsync), key, options, tags, cancellationToken);
        return _gate is not null ? new ValueTask<T>(_gate.ReadAsync<T>(cancellationToken))
            : fails ? ValueTask.FromException<T>(_exception!) : default;
    }

    /// <inheritdoc />
    public override ValueTask SetAsync<T>(
        string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
    {
        return Record(nameof(SetAsync), key, options, tags, cancellationToken) ? ValueTask.FromException(_exception!) : default;
    }

    /// <inheritdoc />
    public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        return Record(nameof(RemoveAsync), key, null, null, cancellationToken) ? ValueTask.FromException(_exception!) : default;
    }

    /// <inheritdoc />
    public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        return Record(nameof(RemoveByTagAsync), tag, null, null, cancellationToken) ? ValueTask.FromException(_exception!) : default;
    }

    /// <summary>Keeps the call, and tells if it throws the exception.</summary>
    private bool Record(string operation, string key, HybridCacheEntryOptions? options, IEnumerable<string>? tags, CancellationToken token)
    {
        _calls.Enqueue(new FakeHybridCacheCall(operation, key, options, tags is null ? null : [.. tags], token));
        var number = Interlocked.Increment(ref _started);
        return _onlyFailingCall == 0 || number == _onlyFailingCall;
    }
}
