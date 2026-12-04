using System.Buffers;
using System.ComponentModel;
using Microsoft.Extensions.Caching.Hybrid;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Caching.Hybrid;

/// <summary>
/// The list of the cached tenants in HybridCache (D413). It is sealed and immutable, so HybridCache keeps the instance in
/// memory with no serializer, and a distributed level stores it in the format of the cached tenants.
/// </summary>
/// <param name="Tenants">The tenants in the ordinal order of the ids.</param>
[ImmutableObject(true)]
public sealed record HybridCacheTenantEntry(IReadOnlyList<TenantEntry> Tenants);

/// <summary>The serializer of <see cref="HybridCacheTenantEntry"/> for a distributed level of HybridCache (D413).</summary>
internal sealed class HybridCacheTenantEntrySerializer : IHybridCacheSerializer<HybridCacheTenantEntry>
{
    public HybridCacheTenantEntry Deserialize(ReadOnlySequence<byte> source) => new(TenantCacheFormat.Read(source));

    public void Serialize(HybridCacheTenantEntry value, IBufferWriter<byte> target) => target.Write(TenantCacheFormat.Write(value.Tenants));
}
