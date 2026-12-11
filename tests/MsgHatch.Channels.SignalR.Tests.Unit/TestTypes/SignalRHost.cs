using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MsgHatch.Channels.SignalR.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.SignalR.Tests.Unit.TestTypes;

/// <summary>Shared by the registration tests: a web host for SignalR, and the test event with a SignalR registration.</summary>
public static class SignalRHost
{
    /// <summary>
    /// The services of <see cref="TestHost.CreateServices"/>, and the <see cref="IHostApplicationLifetime"/> of a web
    /// host, which the services of <c>AddSignalR</c> need.
    /// </summary>
    public static IServiceCollection CreateServices(IReadOnlyDictionary<string, string?>? configuration = null)
    {
        var services = TestHost.CreateServices(configuration: configuration);
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        return services;
    }

    /// <summary>
    /// Builds a host whose transport <c>UseSignalR</c> builds on the doubled hub context <paramref name="hub"/>, which the
    /// host sets after the setup call, with the exception classifiers of the transport (section 7 of the test guide).
    /// </summary>
    public static ServiceProvider BuildWithHub(IHubContext<TestHub> hub, params IExceptionClassifier<SignalRTransport<TestHub>>[] classifiers)
    {
        var services = CreateServices();
        services.AddMsgHatch().UseSignalR<TestHub>();
        services.AddSingleton(hub);
        foreach (var classifier in classifiers)
        {
            services.AddSingleton(classifier);
        }

        return services.Build();
    }

    /// <summary>Builds a host as <see cref="BuildWithHub"/> does, and gives its transport. The test ends the host with the test.</summary>
    public static ITransport TransportOf(IHubContext<TestHub> hub) => BuildWithHub(hub).GetRequiredService<ITransport>();

    public static MsgHatchBuilder AddTestEvent(this MsgHatchBuilder builder) =>
        builder.AddMessage("TestEvent", 1, TestJsonContext.Default.TestEvent, static m => m
            .WithRouter<SignalRRoutesRouter>()
            .WithPayload<TestPayload, TestPayloadLoader>(static p => p.AsSignalR("TestUpdate", 2, SignalRTestJsonContext.Default.SignalREnvelopeTestPayload)));

    public static MsgHatchBuilder AddTestEvent(this MsgHatchBuilder builder, IPayloadLoader<TestEvent, TestPayload> loader) =>
        builder.AddMessage("TestEvent", 1, TestJsonContext.Default.TestEvent, m => m
            .WithRouter<SignalRRoutesRouter>()
            .WithPayload<TestPayload>((_, _) => loader, static p => p.AsSignalR("TestUpdate", 2, SignalRTestJsonContext.Default.SignalREnvelopeTestPayload)));

    /// <summary>The composer of <see cref="AddTestEvent(MsgHatchBuilder, IPayloadLoader{TestEvent, TestPayload})"/>, from the setup, because the composer type is internal (D380).</summary>
    public static async ValueTask<FailureOr<IReadOnlyList<FailureOr<SignalREnvelope<TestPayload>>>>> ComposeAsync(
        IPayloadLoader<TestEvent, TestPayload> loader, ReceivedMessage<TestEvent> message, MessageRoute[] routes, CancellationToken ct)
    {
        var services = CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().AddTestEvent(loader);
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEnvelopeComposer<TestEvent, SignalREnvelope<TestPayload>>>().ComposeAsync(message, routes, ct);
    }
}
