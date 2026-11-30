using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;

namespace ExampleApp.Traffic;

/// <summary>The registration of the live traffic of the example (D337 to D340).</summary>
public static class TrafficSetup
{
    /// <summary>
    /// Wraps the inbox and the outbox dispatch stores of the host with the traffic wrappers (D337). It replaces the last
    /// registration of each store, so call it after the setup method of the stores.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <returns>The services.</returns>
    /// <exception cref="InvalidOperationException">No dispatch store is registered.</exception>
    public static IServiceCollection AddTrafficStores(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<TrafficCounter>();
        Wrap<IInboxDispatchStore>(services, static (provider, inner) => new TrafficInboxDispatchStore(inner, provider.GetRequiredService<TrafficCounter>()));
        Wrap<IOutboxDispatchStore>(services, static (provider, inner) => new TrafficOutboxDispatchStore(inner, provider.GetRequiredService<TrafficCounter>()));
        return services;
    }

    /// <summary>
    /// Registers the validated options of the section <c>TrafficStats</c> and the stats publisher, which sends the live
    /// traffic to <see cref="TrafficHub"/> (D338). The host maps the hub.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTrafficStats(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<TrafficStatsOptions>().BindConfiguration(TrafficStatsOptions.SectionName).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TrafficStatsOptions>, TrafficStatsOptionsValidator>());
        services.TryAddSingleton<TrafficCounter>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TrafficStatsPublisher>();
        services.AddHostedService(static provider => provider.GetRequiredService<TrafficStatsPublisher>());
        return services;
    }

    /// <summary>
    /// Registers the validated options of the section <c>TrafficSimulator</c> and the traffic simulator (D340). The
    /// simulator sends nothing while <see cref="TrafficSimulatorOptions.Enabled"/> is false.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTrafficSimulator(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<TrafficSimulatorOptions>().BindConfiguration(TrafficSimulatorOptions.SectionName).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TrafficSimulatorOptions>, TrafficSimulatorOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TrafficSimulator>();
        services.AddHostedService(static provider => provider.GetRequiredService<TrafficSimulator>());
        return services;
    }

    private static void Wrap<TService>(IServiceCollection services, Func<IServiceProvider, TService, TService> wrap)
        where TService : class
    {
        var index = LastIndexOf<TService>(services);
        var original = services[index];
        services[index] = ServiceDescriptor.Describe(typeof(TService), provider => wrap(provider, InnerOf<TService>(provider, original)), original.Lifetime);
    }

    private static int LastIndexOf<TService>(IServiceCollection services)
    {
        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (services[index].ServiceType == typeof(TService) && !services[index].IsKeyedService)
            {
                return index;
            }
        }

        throw new InvalidOperationException($"No {typeof(TService).Name} is registered. Call AddTrafficStores after the setup method of the stores.");
    }

    private static TService InnerOf<TService>(IServiceProvider provider, ServiceDescriptor original) =>
        (TService)(original.ImplementationInstance
            ?? original.ImplementationFactory?.Invoke(provider)
            ?? ActivatorUtilities.CreateInstance(provider, original.ImplementationType!));
}
