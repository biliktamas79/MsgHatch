namespace MsgHatch;

/// <summary>
/// The equality of a read-only dictionary member of a record with <c>[Equatable]</c> (D388). Two dictionaries are equal when
/// they have the same keys with equal values, in any order. The attribute <c>[DictionaryEquality]</c> of the generator needs
/// <see cref="IDictionary{TKey, TValue}"/>, so a member of the type <see cref="IReadOnlyDictionary{TKey, TValue}"/> names this
/// comparer with <c>[EqualityComparer]</c>.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <typeparam name="TValue">The type of the values.</typeparam>
internal sealed class ReadOnlyDictionaryComparer<TKey, TValue> : IEqualityComparer<IReadOnlyDictionary<TKey, TValue>?>
    where TKey : notnull
{
    /// <summary>The instance that the generated code calls.</summary>
    public static ReadOnlyDictionaryComparer<TKey, TValue> Default { get; } = new();

    /// <inheritdoc />
    public bool Equals(IReadOnlyDictionary<TKey, TValue>? x, IReadOnlyDictionary<TKey, TValue>? y) =>
        ReferenceEquals(x, y)
        || (x is not null && y is not null && x.Count == y.Count
            && x.All(pair => y.TryGetValue(pair.Key, out var value) && EqualityComparer<TValue>.Default.Equals(pair.Value, value)));

    /// <inheritdoc />
    public int GetHashCode(IReadOnlyDictionary<TKey, TValue>? obj)
    {
        var hash = obj?.Count ?? -1;
        foreach (var (key, value) in obj ?? Enumerable.Empty<KeyValuePair<TKey, TValue>>())
        {
            hash ^= HashCode.Combine(key, value);
        }

        return hash;
    }
}
