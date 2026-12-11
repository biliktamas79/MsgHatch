using Microsoft.Extensions.Caching.Hybrid;

namespace MsgHatch.Caching.Hybrid.Tests.Unit.TestTypes;

/// <summary>
/// A HybridCache whose each operation throws the given exception, and that keeps the key of each call. The tenant cache
/// entry is an internal type, so a test replaces the HybridCache of the setup with this one.
/// </summary>
public sealed class ThrowingHybridCache(Exception exception) : HybridCache
{
    private readonly List<string> _keys = [];

    /// <summary>The key of each call, in the order of the calls.</summary>
    public IReadOnlyList<string> Keys => _keys;

    /// <inheritdoc />
    public override ValueTask<T> GetOrCreateAsync<TState, T>(
        string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory, HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) => ThrowFor<T>(key);

    /// <inheritdoc />
    public override ValueTask SetAsync<T>(
        string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) =>
        ThrowFor(key);

    /// <inheritdoc />
    public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) => ThrowFor(key);

    /// <inheritdoc />
    public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) => ThrowFor(tag);

    private ValueTask<T> ThrowFor<T>(string key)
    {
        _keys.Add(key);
        return ValueTask.FromException<T>(exception);
    }

    private ValueTask ThrowFor(string key)
    {
        _keys.Add(key);
        return ValueTask.FromException(exception);
    }
}
