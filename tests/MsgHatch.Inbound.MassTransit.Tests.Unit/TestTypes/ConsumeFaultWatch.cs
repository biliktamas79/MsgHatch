using MassTransit;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

/// <summary>A consume observer of MassTransit that records the first exception of a consume.</summary>
public sealed class ConsumeFaultWatch : IConsumeObserver
{
    private readonly TaskCompletionSource<Exception> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class
    {
        _first.TrySetResult(exception);
        return Task.CompletedTask;
    }

    /// <summary>Waits for the first exception of a consume, at most <see cref="TestHost.HangGuard"/>.</summary>
    public async Task<Exception> FirstAsync(CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        return await _first.Task.WaitAsync(linked.Token);
    }
}
