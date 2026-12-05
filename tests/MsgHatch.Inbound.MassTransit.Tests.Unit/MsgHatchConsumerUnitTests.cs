using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The endpoint method <c>MsgHatchConsumer</c> and its consumer on the in-memory transport of MassTransit (D417, D424).</summary>
public sealed partial class MsgHatchConsumerUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MsgHatchConsumer_Publish_CallsProcessAsyncOneTimeWithTheMessageIdOfMassTransit()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-1" }, c => c.MessageId = messageId, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(
            Arg.Is<OrderPlaced>(static e => e.OrderId == "o-1"), new MessageContext(messageId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_SendToTheQueue_CallsProcessAsyncOneTimeWithTheMessageIdOfMassTransit()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var endpoint = await harness.Bus.GetSendEndpoint(new Uri($"queue:{InboundTestHost.Queue}"));
        var messageId = NewId.NextGuid();

        // Act
        await endpoint.Send(new OrderPlaced { OrderId = "o-2" }, c => c.MessageId = messageId, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(
            Arg.Is<OrderPlaced>(static e => e.OrderId == "o-2"), new MessageContext(messageId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_TwoMessageTypesOnOneEndpoint_EachReachesItsOwnProcessAsync()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        notifications.Processes<OrderShipped>(InboundTestHost.Stored);
        await using var provider = OrdersHost(notifications, static (context, e) =>
        {
            e.MsgHatchConsumer<OrderPlaced>(context);
            e.MsgHatchConsumer<OrderShipped>(context);
        });
        var harness = await StartedHarness(provider);

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-3" }, Ct);
        await harness.Bus.Publish(new OrderShipped { OrderId = "o-4" }, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        Assert.True(await harness.Consumed.Any<OrderShipped>(Ct));
        await notifications.Received(1).ProcessAsync(
            Arg.Is<OrderPlaced>(static e => e.OrderId == "o-3"), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
        await notifications.Received(1).ProcessAsync(
            Arg.Is<OrderShipped>(static e => e.OrderId == "o-4"), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_TwoMessages_ResolveTheNotificationServiceInTwoScopes()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddOrderMessages().UseMassTransitInbound();
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var created = services.ReplaceNotifications(static n => n.Processes<OrderPlaced>(InboundTestHost.Stored));
        await using var provider = services.Build();
        var harness = await StartedHarness(provider);

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-5" }, Ct);
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-6" }, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(static m => m.Context.Message.OrderId == "o-5", Ct));
        Assert.True(await harness.Consumed.Any<OrderPlaced>(static m => m.Context.Message.OrderId == "o-6", Ct));
        Assert.Equal(2, created.Distinct().Count());
    }

    [Fact]
    public async Task MsgHatchConsumer_EventTypeWithNoAddMessage_FailsToStartTheBus()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, static _ => { }).UseMassTransitInbound();
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderShipped>(context)); // OrderShipped has no AddMessage
        await using var provider = services.Build();

        // Act
        var exception = await Record.ExceptionAsync(() => provider.Harness().Start());

        // Assert
        Assert.StartsWith("MsgHatchConsumer<OrderShipped> needs a message type ", Assert.IsType<InvalidOperationException>(exception).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MsgHatchConsumer_HostWithNoUseMassTransitInbound_FailsToStartTheBus()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddOrderMessages(); // no UseMassTransitInbound
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        await using var provider = services.Build();

        // Act
        var exception = await Record.ExceptionAsync(() => provider.Harness().Start());

        // Assert
        Assert.StartsWith("MsgHatchConsumer<OrderPlaced> needs the inbound MassTransit adapter", Assert.IsType<InvalidOperationException>(exception).Message, StringComparison.Ordinal);
    }

    private static ServiceProvider OrdersHost(
        INotificationService notifications, Action<IBusRegistrationContext, IReceiveEndpointConfigurator> endpoint,
        MassTransitInboundMode mode = MassTransitInboundMode.Process)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddOrderMessages().UseMassTransitInbound(o => o.Mode = mode);
        services.AddTestBus(endpoint);
        services.ReplaceNotifications(notifications);
        return services.Build();
    }

    private static async Task<ITestHarness> StartedHarness(IServiceProvider provider)
    {
        var harness = provider.Harness();
        await harness.Start();
        return harness;
    }
}
