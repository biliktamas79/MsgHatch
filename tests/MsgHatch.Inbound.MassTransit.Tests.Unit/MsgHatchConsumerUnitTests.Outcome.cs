using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The outcome of a MassTransit consume for each result and each error of MsgHatch (D420).</summary>
public sealed partial class MsgHatchConsumerUnitTests
{
    public static TheoryData<int> ErrorCodeRows => new()
    {
        { FailureTypes.ValidationFailed.Code },
        { FailureTypes.Unavailable.Code },
        { FailureTypes.Unauthenticated.Code },
        { FailureTypes.Exception.Code },
    };

    public static TheoryData<int, int> RetryFilterRows => new()
    {
        { FailureTypes.Unavailable.Code, 3 },
        { FailureTypes.ValidationFailed.Code, 1 },
    };

    [Fact]
    public async Task MsgHatchConsumer_ResultWithAFailedRoute_CompletesTheMessageWithNoFault()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(new NotificationResult(1, 1, [new Failure(FailureTypes.Unavailable)]));
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);

        // Act
        await harness.Bus.Publish(new OrderPlaced(), Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        Assert.False(await harness.Published.Any<Fault<OrderPlaced>>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ErrorCodeRows))]
    public async Task MsgHatchConsumer_ErrorWithNoRetryPolicy_CallsOneTimeAndMovesTheMessageWithAFault(int errorCode)
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(new Failure(FailureTypes.Find(errorCode)!));
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);

        // Assert
        Assert.Equal(messageId, await provider.MessageIdInTheErrorQueue(Ct));
        Assert.Equal("System.InvalidOperationException", (await FirstFault(harness)).Exceptions[0].ExceptionType);
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_ErrorWithAnException_GivesTheExceptionAsTheInnerException()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(new Failure(FailureTypes.Exception, Exception: new TimeoutException()));
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);

        // Act
        await harness.Bus.Publish(new OrderPlaced(), Ct);

        // Assert
        var exception = (await FirstFault(harness)).Exceptions[0];
        Assert.Equal(("System.InvalidOperationException", "System.TimeoutException"), (exception.ExceptionType, exception.InnerException?.ExceptionType));
    }

    [Fact]
    public async Task MsgHatchConsumer_UnavailableWithTwoImmediateRetries_CallsThreeTimesAndMovesTheMessage()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(new Failure(FailureTypes.Unavailable));
        await using var provider = OrdersHost(notifications, static (context, e) =>
        {
            e.UseMessageRetry(static r => r.Immediate(2));
            e.MsgHatchConsumer<OrderPlaced>(context);
        });
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);

        // Assert
        Assert.Equal(messageId, await provider.MessageIdInTheErrorQueue(Ct));
        Assert.True(await harness.Published.Any<Fault<OrderPlaced>>(Ct));
        await notifications.Received(3).ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(RetryFilterRows))]
    public async Task MsgHatchConsumer_RetryFilterOfTheReadme_RetriesOnlyATransientError(int errorCode, int expectedCalls)
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(new Failure(FailureTypes.Find(errorCode)!));
        await using var provider = OrdersHost(notifications, static (context, e) =>
        {
            #region readme:retry
            e.UseMessageRetry(r =>
            {
                r.Immediate(2);
                r.Ignore<InvalidOperationException>(static x => x.Data["MsgHatch.Transient"] is false);
            });
            e.MsgHatchConsumer<OrderPlaced>(context);
            #endregion
        });
        var harness = await StartedHarness(provider);

        // Act
        await harness.Bus.Publish(new OrderPlaced(), Ct);

        // Assert
        Assert.NotNull(await provider.MessageIdInTheErrorQueue(Ct));
        await notifications.Received(expectedCalls).ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_StopOfTheBusDuringACall_ThrowsOperationCanceledExceptionWithTheCancelledToken()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var notifications = Substitute.For<INotificationService>();
        notifications.ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>())
            .Returns(call => CancelledAfterTheToken(started, call.ArgAt<CancellationToken>(2)));
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var faults = new ConsumeWatch();
        harness.Bus.ConnectConsumeObserver(faults);
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        await harness.Bus.Publish(new OrderPlaced(), Ct);
        await started.Task.WaitAsync(guard.Token);
        using var stop = new CancellationTokenSource();

        // Act
        var stopping = provider.GetRequiredService<IBusControl>().StopAsync(stop.Token);
        await stop.CancelAsync();
        await stopping.WaitAsync(guard.Token);

        // Assert
        var exception = Assert.IsType<OperationCanceledException>(await faults.FirstFaultAsync(Ct));
        Assert.True(exception.CancellationToken.IsCancellationRequested);
        await notifications.Received(1).ProcessAsync(
            Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Is<CancellationToken>(static t => t.IsCancellationRequested));
    }

    private static async ValueTask<FailureOr<NotificationResult>> CancelledAfterTheToken(TaskCompletionSource started, CancellationToken ct)
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (ct.Register(() => cancelled.TrySetResult()))
        {
            started.TrySetResult();
            await cancelled.Task;
        }

        return new Failure(FailureTypes.OperationCancelled);
    }

    private static async Task<Fault<OrderPlaced>> FirstFault(ITestHarness harness)
    {
        Assert.True(await harness.Published.Any<Fault<OrderPlaced>>(Ct));
        return harness.Published.Select<Fault<OrderPlaced>>().First().Context.Message;
    }
}
