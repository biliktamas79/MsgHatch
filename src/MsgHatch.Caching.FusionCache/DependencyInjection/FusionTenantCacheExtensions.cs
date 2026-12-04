using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Caching.FusionCache.DependencyInjection;

/// <summary>The setup method of the FusionCache tenant cache backend (section 4.7, D413).</summary>
public static class FusionTenantCacheExtensions
{
    /// <summary>
    /// Selects <see cref="FusionCacheTenantBackend"/> as the backend of the tenant cache (D412), and registers the named
    /// FusionCache <see cref="FusionCacheTenantBackend.CacheName"/>. The FusionCache instances of the host do not change. The
    /// options bind from the section <c>TenantCache</c> under the root of <c>AddMsgHatch</c>, by default
    /// <c>MsgHatch:TenantCache</c>, and a value from code wins.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the tenant cache options in code.</param>
    /// <param name="configureFusionCache">
    /// An optional change of the named FusionCache, for example a distributed level with its serializer, or a backplane.
    /// </param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseFusionTenantCache(
        this MsgHatchBuilder builder, Action<TenantCacheOptions>? configure = null, Action<IFusionCacheBuilder>? configureFusionCache = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var fusionCache = builder.Services.AddFusionCache(FusionCacheTenantBackend.CacheName);
        configureFusionCache?.Invoke(fusionCache);
        return builder.UseTenantCache(
            static services => new FusionCacheTenantBackend(services.GetRequiredService<IFusionCacheProvider>()),
            configure,
            nameof(UseFusionTenantCache));
    }
}
