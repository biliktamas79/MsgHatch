using MassTransit;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The mode Accept: the consumer gives each event to <c>AcceptAsync</c>, and not to <c>ProcessAsync</c> (D418).</summary>
public sealed partial class MsgHatchConsumerUnitTests
{
    [Fact]
    public async Task MsgHatchConsumer_ModeAccept_CallsAcceptAsyncAndNotProcessAsync()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        await using var provider = OrdersHost(
            notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), MassTransitInboundMode.Accept);
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();
        notifications.Accepts<OrderPlaced>(messageId);

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-5" }, c => c.MessageId = messageId, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        Assert.False(await harness.Published.Any<Fault<OrderPlaced>>(Ct));
        await notifications.Received(1).AcceptAsync(
            Arg.Is<OrderPlaced>(static e => e.OrderId == "o-5"), new MessageContext(messageId), Arg.Any<CancellationToken>());
        await notifications.DidNotReceive().ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_ModeAcceptWithUnavailable_CallsOneTimeAndMovesTheMessage()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Accepts<OrderPlaced>(new Failure(FailureTypes.Unavailable));
        await using var provider = OrdersHost(
            notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), MassTransitInboundMode.Accept);
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);

        // Assert
        Assert.Equal(messageId, await provider.MessageIdInTheErrorQueue(Ct));
        await notifications.Received(1).AcceptAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }
}
