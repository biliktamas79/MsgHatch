using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Caching;

/// <summary>
/// The format of the cached tenants (D412, D413): the UTF-8 JSON of a list of tenants from a source-generated context. A
/// distributed level of the cache stores the bytes with no serializer of the host. Each key of the format ends with its
/// version, so a version of the library never reads the format of another version. Each cache package compiles this file.
/// </summary>
internal static class TenantCacheFormat
{
    /// <summary>Gives the key of an entry in this format.</summary>
    public static string KeyOf(string key) => key + ":v1";

    /// <summary>Writes the tenants as UTF-8 JSON.</summary>
    public static byte[] WriteTenantList(IReadOnlyList<TenantEntry> tenants) =>
        JsonSerializer.SerializeToUtf8Bytes([.. tenants.Select(CachedTenant.From)], TenantCacheJson.Default.CachedTenantArray);

    /// <summary>Reads the tenants of UTF-8 JSON.</summary>
    /// <exception cref="JsonException">The bytes are not a list of this format.</exception>
    /// <exception cref="ArgumentException">An id in the bytes is not valid.</exception>
    public static IReadOnlyList<TenantEntry> ReadTenantList(ReadOnlySequence<byte> source)
    {
        var reader = new Utf8JsonReader(source);
        var cached = JsonSerializer.Deserialize(ref reader, TenantCacheJson.Default.CachedTenantArray)
            ?? throw new JsonException("The cached tenants must be a JSON list. They are the JSON null.");
        return [.. cached.Select(static tenant => tenant.ToEntry())];
    }
}

/// <summary>One tenant of <see cref="TenantCacheFormat"/>.</summary>
internal sealed record CachedTenant(string Tenant, string? DisplayName, string? Description, int Revision, DateTime LastModifiedAtUtc)
{
    public static CachedTenant From(TenantEntry entry) =>
        new(entry.Tenant.Value, entry.DisplayName, entry.Description, entry.Revision, entry.LastModifiedAtUtc);

    public TenantEntry ToEntry() => new()
    {
        Tenant = new TenantId(Tenant),
        DisplayName = DisplayName,
        Description = Description,
        Revision = Revision,
        LastModifiedAtUtc = LastModifiedAtUtc,
    };
}

/// <summary>The JSON type information of <see cref="TenantCacheFormat"/>. Names are camelCase (D23).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CachedTenant[]))]
internal sealed partial class TenantCacheJson : JsonSerializerContext;
