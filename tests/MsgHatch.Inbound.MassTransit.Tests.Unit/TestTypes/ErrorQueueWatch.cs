using MassTransit;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

/// <summary>
/// The watcher of the error queue of the test bus. The test harness of MassTransit lists a message id only one time, so its
/// list of the consumed messages has no second consume of a message in the error queue.
/// </summary>
public sealed class ErrorQueueWatch
{
    private readonly TaskCompletionSource<ConsumeContext> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Add(ConsumeContext context) => _first.TrySetResult(context);

    /// <summary>Waits for the first message in the error queue, at most <see cref="TestHost.HangGuard"/>.</summary>
    public async Task<ConsumeContext> FirstAsync(CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        return await _first.Task.WaitAsync(linked.Token);
    }
}
