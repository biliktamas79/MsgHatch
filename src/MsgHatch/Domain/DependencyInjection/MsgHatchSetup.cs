using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>
/// What the setup methods registered: one instance in the service collection. The setup methods fill it before
/// the container is built, and the container only reads it.
/// </summary>
internal sealed class MsgHatchSetup(string configSectionPath)
{
    public string ConfigSectionPath { get; } = configSectionPath;

    public List<string> OtherConfigSectionPaths { get; } = [];

    public List<ChannelDescriptor> Channels { get; } = [];

    public List<ContentTypeEntry> ContentTypes { get; } = [];

    public List<IMessageHandler> Messages { get; } = [];

    public List<ImplementationSelection> Selections { get; } = [];

    public List<ImplementationSelection> SharedOptionsValues { get; } = [];

    public HashSet<Type> TenantServiceTypes { get; } = [];

    public HashSet<ChannelId> ChannelsWithOptions { get; } = [];

    /// <summary>The content types whose messages can have attachment files (D609).</summary>
    public HashSet<string> AttachmentContentTypes { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The health checks that a setup method added, by the key of the check, so a second call for the same check adds no
    /// second registration, and the startup validation finds a check with no store (D432).
    /// </summary>
    public Dictionary<string, HealthCheckSetup> HealthChecks { get; } = new(StringComparer.Ordinal);

    public IOpenRouterFactory? OpenRouterFactory { get; set; }

    /// <summary>The setup method that selects one storage for each tenant, which needs a selected tenant source (D393), or null.</summary>
    public string? StorageForEachTenantMethod { get; set; }

    /// <summary>The setup methods that turn on the tenant cache: <c>UseStoredTenants</c> and each selection of a tenant cache backend (D412).</summary>
    public IEnumerable<string> TenantCacheMethods =>
        Selections.Where(static selection => selection.Service == typeof(ITenantCacheBackend)
                || (selection.Service == typeof(ITenantSource) && selection.SetupMethod == nameof(MsgHatchBuilder.UseStoredTenants)))
            .Select(static selection => selection.SetupMethod);

    /// <summary>True after the first call that registered the options and the services of the tenant cache (D558).</summary>
    public bool TenantCacheAdded { get; set; }

    public bool CachesTenants => TenantCacheMethods.Any();

    public void Select(Type service, string setupMethod) => Selections.Add(new ImplementationSelection(service, setupMethod));

    public string SectionPathOf(string sectionKey) => $"{ConfigSectionPath}:{sectionKey}";

    public void UseConfigSectionPath(string? configSectionPath)
    {
        if (configSectionPath is not null && !string.Equals(configSectionPath, ConfigSectionPath, StringComparison.OrdinalIgnoreCase))
        {
            OtherConfigSectionPaths.Add(configSectionPath);
        }
    }
}

internal readonly record struct ImplementationSelection(Type Service, string SetupMethod);

/// <summary>A health check of a setup method, the dispatch store that it reads or null, and the channel of a channel check or null.</summary>
internal readonly record struct HealthCheckSetup(string SetupMethod, Type? Store, ChannelId? Channel = null);
