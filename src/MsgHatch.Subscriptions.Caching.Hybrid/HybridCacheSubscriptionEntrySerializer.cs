using System.Buffers;
using Microsoft.Extensions.Caching.Hybrid;

namespace MsgHatch.Subscriptions.Caching.Hybrid;

/// <summary>
/// Writes a <see cref="HybridCacheSubscriptionEntry"/> in the format of the cached subscriptions (D387), so a distributed
/// level of HybridCache stores it with no serializer of the host. HybridCache keeps the entry in memory as the instance
/// (D152).
/// </summary>
/// <param name="settingsJson">The serializer of the channel settings.</param>
internal sealed class HybridCacheSubscriptionEntrySerializer(ChannelSettingsJson settingsJson) : IHybridCacheSerializer<HybridCacheSubscriptionEntry>
{
    public HybridCacheSubscriptionEntry Deserialize(ReadOnlySequence<byte> source) => new(SubscriptionCacheFormat.Read(source, settingsJson));

    public void Serialize(HybridCacheSubscriptionEntry value, IBufferWriter<byte> target) =>
        SubscriptionCacheFormat.Write(target, value.Subscriptions, settingsJson);
}
