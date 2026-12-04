using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;

namespace MsgHatch.Caching.Hybrid.DependencyInjection;

/// <summary>The setup method of the HybridCache tenant cache backend (section 4.7, D413).</summary>
public static class HybridTenantCacheExtensions
{
    /// <summary>
    /// Selects <see cref="HybridCacheTenantBackend"/> as the backend of the tenant cache (D412), and registers HybridCache
    /// with <c>AddHybridCache</c>, with the serializer of <see cref="HybridCacheTenantListEntry"/>. A HybridCache that the host
    /// already registered stays. The options bind from the section <c>TenantCache</c> under the root of <c>AddMsgHatch</c>,
    /// by default <c>MsgHatch:TenantCache</c>, and a value from code wins.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the tenant cache options in code.</param>
    /// <param name="configureHybridCache">An optional change of the options of HybridCache, which the whole host shares.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseHybridTenantCache(
        this MsgHatchBuilder builder, Action<TenantCacheOptions>? configure = null, Action<HybridCacheOptions>? configureHybridCache = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var hybridCache = configureHybridCache is null ? builder.Services.AddHybridCache() : builder.Services.AddHybridCache(configureHybridCache);
        hybridCache.AddSerializer<HybridCacheTenantListEntry, HybridCacheTenantListEntrySerializer>();
        return builder.UseTenantCache(
            static services => new HybridCacheTenantBackend(services.GetRequiredService<HybridCache>()),
            configure,
            nameof(UseHybridTenantCache));
    }
}
