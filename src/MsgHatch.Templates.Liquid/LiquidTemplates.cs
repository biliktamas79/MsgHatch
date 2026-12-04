using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Fluid;
using Microsoft.Extensions.DependencyInjection;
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

    private sealed class Factory(Assembly[] memberAssemblies) : ITemplateEngineFactory
    {
        private readonly ConcurrentDictionary<Type, TemplateOptions> _options = new();

        public string Name => "liquid";

        public ITemplateEngine<TPayload> Create<TPayload>(IServiceProvider tenantServices, TenantKey key) =>
            new LiquidTemplateEngine<TPayload>(
                TemplateSelector.For(tenantServices, key),
                tenantServices.GetRequiredService<TimeProvider>(),
                OptionsOf<TPayload>());

        private TemplateOptions OptionsOf<TPayload>() =>
            memberAssemblies.Length == 0
                ? LiquidOptions<TPayload>.Options
                : _options.GetOrAdd(typeof(TPayload), static (_, assemblies) => LiquidOptions<TPayload>.Create(assemblies), memberAssemblies);
    }
}
