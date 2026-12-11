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
internal sealed record HybridCacheTenantListEntry(IReadOnlyList<TenantEntry> Tenants);

/// <summary>The serializer of <see cref="HybridCacheTenantListEntry"/> for a distributed level of HybridCache (D413).</summary>
internal sealed class HybridCacheTenantListEntrySerializer : IHybridCacheSerializer<HybridCacheTenantListEntry>
{
    public HybridCacheTenantListEntry Deserialize(ReadOnlySequence<byte> source) => new(TenantCacheFormat.ReadTenantList(source));

    public void Serialize(HybridCacheTenantListEntry value, IBufferWriter<byte> target) => target.Write(TenantCacheFormat.WriteTenantList(value.Tenants));
}
