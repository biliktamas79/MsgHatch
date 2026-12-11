using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Integration.TestTypes;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Inbound.MassTransit.Tests.Integration;

/// <summary>
/// The consumer on the RabbitMQ broker of <see cref="RabbitMqBroker"/>, with the real pipeline of MsgHatch on the in-memory
/// stores (D424). Each test has its own queues and exchanges, and deletes them at its end.
/// </summary>
public sealed class MsgHatchConsumerIntegTests : IAsyncDisposable
{
    private readonly RabbitMqTestBus _bus = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _bus.DisposeAsync();

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task MsgHatchConsumer_Publish_StoresTheOutgoingMessagesOfTheEvent()
    {
        // Arrange
        await _bus.StartAsync(InboundTestHost.TwoRoutes(), static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), Ct);
        var messageId = NewId.NextGuid();

        // Act
        await _bus.Bus.Publish(new OrderPlaced { OrderId = "o-1" }, c => c.MessageId = messageId, Ct);
        var exception = await _bus.Consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        Assert.Equal([("a1", messageId), ("a2", messageId)], Outgoing());
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task MsgHatchConsumer_SendToTheQueue_StoresTheOutgoingMessagesOfTheEvent()
    {
        // Arrange
        await _bus.StartAsync(InboundTestHost.TwoRoutes(), static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), Ct);
        var endpoint = await _bus.Bus.GetSendEndpoint(new Uri($"queue:{_bus.Queue}"));
        var messageId = NewId.NextGuid();

        // Act
        await endpoint.Send(new OrderPlaced { OrderId = "o-2" }, c => c.MessageId = messageId, Ct);
        var exception = await _bus.Consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        Assert.Equal([("a1", messageId), ("a2", messageId)], Outgoing());
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task MsgHatchConsumer_PermanentError_MovesTheMessageToTheErrorQueueWithTheExceptionTypeHeader()
    {
        // Arrange
        var router = RouterFailing(FailureTypes.ValidationFailed);
        await _bus.StartAsync(router, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), Ct);
        var messageId = NewId.NextGuid();

        // Act
        await _bus.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);
        var moved = await _bus.NextErrorMessageAsync(Ct);

        // Assert
        Assert.Equal(
            (messageId.ToString(), "System.InvalidOperationException"),
            (moved.BasicProperties.MessageId, RabbitMqTestBus.HeaderOf(moved, "MT-Fault-ExceptionType")));
        await router.Received(1).RouteAsync(Arg.Any<ReceivedMessage<OrderPlaced>>(), Arg.Any<CancellationToken>());
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task MsgHatchConsumer_TransientErrorWithTheRetryFilterOfTheReadme_RunsThreeTimesAndMovesTheMessage()
    {
        // Arrange
        var router = RouterFailing(FailureTypes.Unavailable);
        await _bus.StartAsync(router, static (context, e) =>
        {
            e.UseMessageRetry(r =>
            {
                r.Immediate(2);
                r.Ignore<InvalidOperationException>(static x => x.Data["MsgHatch.Transient"] is false);
            });
            e.MsgHatchConsumer<OrderPlaced>(context);
        }, Ct);
        var messageId = NewId.NextGuid();

        // Act
        await _bus.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);
        var moved = await _bus.NextErrorMessageAsync(Ct);

        // Assert
        Assert.Equal(messageId.ToString(), moved.BasicProperties.MessageId);
        await router.Received(3).RouteAsync(Arg.Any<ReceivedMessage<OrderPlaced>>(), Arg.Any<CancellationToken>());
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task MsgHatchConsumer_StopOfTheBusDuringACall_ThrowsOperationCanceledExceptionAndMovesNothingToTheErrorQueue()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _bus.StartAsync(RouterCancelledAfterTheToken(started), static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context), Ct);
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        await _bus.Bus.Publish(new OrderPlaced(), Ct);
        await started.Task.WaitAsync(guard.Token);
        using var stop = new CancellationTokenSource();

        // Act
        var stopping = _bus.Bus.StopAsync(stop.Token);
        await stop.CancelAsync();
        await stopping.WaitAsync(guard.Token);

        // Assert
        Assert.IsType<OperationCanceledException>(await _bus.Consumes.FirstFaultAsync(Ct));
        Assert.Equal(0u, (await _bus.MessageCountsAsync(Ct)).ErrorQueue);
    }

    private (string Text, Guid SourceMessageId)[] Outgoing() =>
        [.. _bus.Services.GetRequiredService<InMemoryOutboxStore>().GetMessages()
            .Select(static m => (((TestEnvelope)m.Content).Text, m.SourceMessageId))
            .Order()];

    private static IMessageRouter<OrderPlaced> RouterFailing(FailureType type)
    {
        var router = Substitute.For<IMessageRouter<OrderPlaced>>();
        router.RouteAsync(default!, default)
            .ReturnsForAnyArgs(_ => ValueTask.FromResult<FailureOr<IReadOnlyList<MessageRoute>>>(new Failure(type)));
        return router;
    }

    private static IMessageRouter<OrderPlaced> RouterCancelledAfterTheToken(TaskCompletionSource started)
    {
        var router = Substitute.For<IMessageRouter<OrderPlaced>>();
        router.RouteAsync(default!, default).ReturnsForAnyArgs(call => CancelledAfterTheToken(started, call.ArgAt<CancellationToken>(1)));
        return router;
    }

    private static async ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> CancelledAfterTheToken(TaskCompletionSource started, CancellationToken ct)
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (ct.Register(() => cancelled.TrySetResult()))
        {
            started.TrySetResult();
            await cancelled.Task;
        }

        return new Failure(FailureTypes.OperationCancelled);
    }
}
