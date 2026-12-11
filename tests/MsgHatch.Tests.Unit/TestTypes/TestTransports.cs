using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using NSubstitute;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>Shared by the transport and dispatch tests: transport substitutes of one channel.</summary>
public static class TestTransports
{
    public static ITransport For(ChannelId channel, FailureOr<PublishReceipt>? result = null)
    {
        var transport = Substitute.For<ITransport>();
        transport.Channel.Returns(channel);
        transport.SendAsync(default!, default, default)
            .ReturnsForAnyArgs(ValueTask.FromResult(result ?? new PublishReceipt("provider-1")));
        return transport;
    }

    /// <summary>A transport whose send completes only when its token is cancelled. <paramref name="sendStarted"/> completes at the first send.</summary>
    public static ITransport NeverCompleting(ChannelId channel, TaskCompletionSource sendStarted)
    {
        var transport = Substitute.For<ITransport>();
        transport.Channel.Returns(channel);
        transport.SendAsync(default!, default, default)
            .ReturnsForAnyArgs(call => new ValueTask<FailureOr<PublishReceipt>>(WaitUntilCancelledAsync(sendStarted, call.ArgAt<CancellationToken>(2))));
        return transport;
    }

    /// <summary>
    /// A transport whose send ignores its token, and completes only after <paramref name="end"/> completes.
    /// <paramref name="sendStarted"/> completes at the first send.
    /// </summary>
    public static ITransport EndingAfter(ChannelId channel, TaskCompletionSource sendStarted, Task end)
    {
        var transport = Substitute.For<ITransport>();
        transport.Channel.Returns(channel);
        transport.SendAsync(default!, default, default)
            .ReturnsForAnyArgs(_ => new ValueTask<FailureOr<PublishReceipt>>(WaitForTheEndAsync(sendStarted, end)));
        return transport;
    }

    private static async Task<FailureOr<PublishReceipt>> WaitForTheEndAsync(TaskCompletionSource sendStarted, Task end)
    {
        sendStarted.TrySetResult();
        await end.WaitAsync(TestHost.HangGuard, TimeProvider.System);
        return new Failure(FailureTypes.OperationCancelled);
    }

    private static async Task<FailureOr<PublishReceipt>> WaitUntilCancelledAsync(TaskCompletionSource sendStarted, CancellationToken ct)
    {
        sendStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        return new Failure(FailureTypes.OperationCancelled);
    }
}
