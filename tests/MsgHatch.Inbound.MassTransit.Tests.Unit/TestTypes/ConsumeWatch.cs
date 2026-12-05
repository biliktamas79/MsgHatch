using System.Threading.Channels;
using MassTransit;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

/// <summary>
/// A consume observer of MassTransit that records the first exception of a consume, and the end of each consume. The test
/// harness of MassTransit lists a message id only one time, so its list of the consumed messages has no second delivery
/// of one message.
/// </summary>
public sealed class ConsumeWatch : IConsumeObserver
{
    private readonly TaskCompletionSource<Exception> _firstFault = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Channel<Exception?> _ends = Channel.CreateUnbounded<Exception?>();

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class
    {
        _ends.Writer.TryWrite(null);
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class
    {
        _firstFault.TrySetResult(exception);
        _ends.Writer.TryWrite(exception);
        return Task.CompletedTask;
    }

    /// <summary>Waits for the first exception of a consume, at most <see cref="TestHost.HangGuard"/>.</summary>
    public async Task<Exception> FirstFaultAsync(CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        return await _firstFault.Task.WaitAsync(linked.Token);
    }

    /// <summary>Waits for the end of the next consume, at most <see cref="TestHost.HangGuard"/>, and gives its exception, or null.</summary>
    public async Task<Exception?> NextEndAsync(CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        return await _ends.Reader.ReadAsync(linked.Token);
    }
}
