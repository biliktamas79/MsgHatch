using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Broker.Wolverine.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;
using Wolverine;
using Wolverine.Runtime;

namespace MsgHatch.Channels.Broker.Wolverine.Tests.Unit.TestTypes;

/// <summary>
/// The host of a Wolverine client test: <c>UseWolverineBroker</c> builds the client, and the host replaces the message bus
/// or the runtime of Wolverine and the exception classifiers after the setup call (section 7 of the test guide). The host
/// is never started, so the startup validation of the setup does not run.
/// </summary>
public static class WolverineHost
{
    /// <summary>Builds a host whose client sends through the doubled bus <paramref name="bus"/>.</summary>
    public static ServiceProvider Build(IMessageBus bus, params IExceptionClassifier<WolverineBrokerClient>[] classifiers)
    {
        var services = ServicesWith(classifiers);
        services.AddKeyedSingleton<Func<IMessageBus>>(WolverineBrokerExtensions.MessageBusKey, (_, _) => () => bus);
        return services.Build();
    }

    /// <summary>
    /// Builds a host whose client sends through a new bus on the Wolverine runtime <paramref name="runtime"/>. The host can
    /// also register an unkeyed message bus function, which the client must not use.
    /// </summary>
    public static ServiceProvider Build(IWolverineRuntime runtime, Func<IMessageBus>? unkeyedMessageBusFactory = null)
    {
        var services = ServicesWith([]);
        services.AddSingleton(runtime);
        if (unkeyedMessageBusFactory is not null)
        {
            services.AddSingleton(unkeyedMessageBusFactory);
        }

        return services.Build();
    }

    /// <summary>Builds a host as <see cref="Build(IMessageBus, IExceptionClassifier{WolverineBrokerClient}[])"/> does, and gives its broker client. The test ends the host with the test.</summary>
    public static IBrokerClient ClientOf(IMessageBus bus) => Build(bus).GetRequiredService<IBrokerClient>();

    private static IServiceCollection ServicesWith(IExceptionClassifier<WolverineBrokerClient>[] classifiers)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseWolverineBroker();
        foreach (var classifier in classifiers)
        {
            services.AddSingleton(classifier);
        }

        return services;
    }
}
