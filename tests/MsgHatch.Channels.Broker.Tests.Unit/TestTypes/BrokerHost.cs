using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Broker.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Broker.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the registration tests: the test event with a broker registration, and the content type of
/// <see cref="BrokerMessages"/> for a host with no message type, which the broker transport needs (D299).
/// </summary>
public static class BrokerHost
{
    public static MsgHatchBuilder AddContentTypeOfBrokerMessages(this MsgHatchBuilder builder)
    {
        builder.Services.AddSingleton(BrokerMessages.ARegistry());
        return builder;
    }

    public static MsgHatchBuilder AddTestEvent(this MsgHatchBuilder builder) =>
        builder.AddMessage("TestEvent", 1, TestJsonContext.Default.TestEvent, static m => m
            .WithRouter<BrokerRoutesRouter>()
            .WithPayload<TestPayload, TestPayloadLoader>(static p => p.AsBroker("TestMessage", 2, BrokerTestJsonContext.Default.BrokerEnvelopeTestPayload)));

    public static MsgHatchBuilder AddTestEvent(this MsgHatchBuilder builder, IPayloadLoader<TestEvent, TestPayload> loader) =>
        builder.AddMessage("TestEvent", 1, TestJsonContext.Default.TestEvent, m => m
            .WithRouter<BrokerRoutesRouter>()
            .WithPayload<TestPayload>((_, _) => loader, static p => p.AsBroker("TestMessage", 2, BrokerTestJsonContext.Default.BrokerEnvelopeTestPayload)));

    /// <summary>The composer of <see cref="AddTestEvent(MsgHatchBuilder, IPayloadLoader{TestEvent, TestPayload})"/>, from the setup, because the composer type is internal (D380).</summary>
    public static async ValueTask<ErrorOr<IReadOnlyList<ErrorOr<BrokerEnvelope<TestPayload>>>>> ComposeAsync(
        IPayloadLoader<TestEvent, TestPayload> loader, ReceivedMessage<TestEvent> message, MessageRoute[] routes, CancellationToken ct)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().AddTestEvent(loader);
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEnvelopeComposer<TestEvent, BrokerEnvelope<TestPayload>>>().ComposeAsync(message, routes, ct);
    }
}
