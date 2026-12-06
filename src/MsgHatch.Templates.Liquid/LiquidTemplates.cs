using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Fluid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>The engine factory of the Liquid engine (D216), for example <c>p.AsEmail("OrderShipped", LiquidTemplates.Engine)</c>.</summary>
public static class LiquidTemplates
{
    /// <summary>
    /// Gets the factory that makes the Liquid engine of a payload type for one tenant key. A template reads the members of
    /// the types of the assembly of the payload only (D385).
    /// </summary>
    public static ITemplateEngineFactory Engine
    {
        [RequiresUnreferencedCode(NotTrimSafe.Fluid)]
        [RequiresDynamicCode(NotTrimSafe.Fluid)]
        get;
    } = new Factory([]);

    /// <summary>
    /// Gives a factory of the Liquid engine whose templates also read the members of the types of the given assemblies, for
    /// example a contracts assembly of the host with the type of a property of the payload (D385).
    /// </summary>
    /// <param name="memberAssemblies">The assemblies of the member types, in addition to the assembly of the payload.</param>
    /// <returns>The factory.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.Fluid)]
    [RequiresDynamicCode(NotTrimSafe.Fluid)]
    public static ITemplateEngineFactory EngineWith(params Assembly[] memberAssemblies)
    {
        ArgumentNullException.ThrowIfNull(memberAssemblies);
        return new Factory([.. memberAssemblies]);
    }

    /// <summary>The factory of the engines. It builds the Fluid options one time for each payload type and each limit of the parse caches (D500).</summary>
    private sealed class Factory(Assembly[] memberAssemblies) : ITemplateEngineFactory
    {
        private readonly ConcurrentDictionary<(Type Payload, int MaxEntries), TemplateOptions> _options = new();

        public string Name => "liquid";

        public ITemplateEngine<TPayload> Create<TPayload>(IServiceProvider tenantServices, TenantKey key)
        {
            var maxEntries = tenantServices.GetRequiredService<IOptions<TemplateCacheOptions>>().Value.MaxEntries;
            return new LiquidTemplateEngine<TPayload>(
                TemplateSelector.For(tenantServices, key),
                tenantServices.GetRequiredService<TimeProvider>(),
                OptionsOf<TPayload>(maxEntries),
                maxEntries);
        }

        private TemplateOptions OptionsOf<TPayload>(int maxEntries) =>
            _options.GetOrAdd(
                (typeof(TPayload), maxEntries), static (key, assemblies) => LiquidOptions<TPayload>.Create(assemblies, key.MaxEntries), memberAssemblies);
    }
}
