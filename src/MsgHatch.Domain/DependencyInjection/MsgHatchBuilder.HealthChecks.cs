using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Health;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The setup methods of the health checks (D432).</summary>
public sealed partial class MsgHatchBuilder
{
    /// <summary>
    /// Adds the dispatch check to the health checks of the host (D430, D436): whether each dispatch loop of the process runs
    /// its <c>RunAsync</c>. It calls <c>AddHealthChecks</c>. The options bind from the section <c>DispatchCheck</c> under the
    /// root of <c>AddMsgHatch</c>, by default <c>MsgHatch:DispatchCheck</c>, and a value from code wins in each order of
    /// the calls. A second call adds no second registration, and its change also applies.
    /// </summary>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithDispatchHealthCheck(Action<DispatchCheckOptions>? configure = null)
    {
        if (Setup.HealthChecks.Add("dispatch"))
        {
            Services.AddOptions<DispatchCheckOptions>().BindConfiguration(SectionPathOf(DispatchCheckOptions.SectionKey)).ValidateOnStart();
            Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DispatchCheckOptions>, DispatchCheckOptionsValidator>());
            AddHealthCheckRegistration<DispatchCheckOptions>(Options.DefaultName, static (services, options) =>
            {
                var check = new DispatchHealthCheck(services.GetRequiredService<DispatchLoops>());
                return new HealthCheckRegistration(
                    options.Name, _ => check, options.FailureStatus, HealthCheckTags.Of(options.Tags, "msghatch-dispatch"), options.Timeout);
            });
        }

        ConfigureHealthCheck(Options.DefaultName, configure);
        return this;
    }

    /// <summary>
    /// Adds the registration of a check to the options of <c>HealthCheckService</c>, from the options of the check, so the
    /// configuration of the host can change its name, tags, timeout, and statuses (D432). The constructor with a factory
    /// keeps the package free of reflection (D438).
    /// </summary>
    private void AddHealthCheckRegistration<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        string name, Func<IServiceProvider, TOptions, HealthCheckRegistration> registration)
        where TOptions : class
    {
        Services.AddHealthChecks();
        Services.AddSingleton<IConfigureOptions<HealthCheckServiceOptions>>(services => new ConfigureOptions<HealthCheckServiceOptions>(
            options => options.Registrations.Add(registration(services, services.GetRequiredService<IOptionsMonitor<TOptions>>().Get(name)))));
    }

    private void ConfigureHealthCheck<TOptions>(string name, Action<TOptions>? configure)
        where TOptions : class
    {
        if (configure is not null)
        {
            Services.Configure(name, configure);
        }
    }
}
