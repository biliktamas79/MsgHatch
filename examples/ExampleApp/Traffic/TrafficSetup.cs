using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ExampleApp.Traffic;

/// <summary>The registration of the traffic simulator of the example (D340, D349). The library counts and streams the traffic.</summary>
public static class TrafficSetup
{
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
}
