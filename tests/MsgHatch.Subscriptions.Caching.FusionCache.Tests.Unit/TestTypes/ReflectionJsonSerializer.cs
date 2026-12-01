using System.Text.Json;
using ZiggyCreatures.Caching.Fusion.Serialization;

namespace MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit.TestTypes;

/// <summary>
/// A FusionCache serializer with the reflection JSON of System.Text.Json and its default options, as the serializer
/// package <c>ZiggyCreatures.FusionCache.Serialization.SystemTextJson</c> of a host gives it.
/// </summary>
public sealed class ReflectionJsonSerializer : IFusionCacheSerializer
{
    public byte[] Serialize<T>(T? obj) => JsonSerializer.SerializeToUtf8Bytes(obj);

    public T? Deserialize<T>(byte[] data) => JsonSerializer.Deserialize<T>(data);

    public ValueTask<byte[]> SerializeAsync<T>(T? obj, CancellationToken token = default) => ValueTask.FromResult(Serialize(obj));

    public ValueTask<T?> DeserializeAsync<T>(byte[] data, CancellationToken token = default) => ValueTask.FromResult(Deserialize<T>(data));
}
