using System.Runtime.CompilerServices;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Tests.Performance;

/// <summary>
/// The transport of the benchmark channel that yields before each receipt, as a transport with a network call does. So
/// each work method of a send completes asynchronously, and its state machine moves to the heap (A-11). The transport
/// pools its own state machine, so its bytes are only those of the pool.
/// </summary>
public sealed class YieldingPerfTransport : ITransport
{
    private static readonly FailureOr<PublishReceipt> _receipt = FailureOr<PublishReceipt>.ForValue(new PublishReceipt(null));

    public ChannelId Channel => PerfChannel.Id;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(OutgoingMessage message, string? redirectTo, CancellationToken ct)
    {
        await Task.Yield();
        return _receipt;
    }

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
