using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The traffic wrapper of the inbox dispatch store (D343). Each member calls the inner store, and returns its result with
/// no change. A completed message and a failed try count after the inner store returns no error.
/// </summary>
internal sealed class TrafficInboxDispatchStore(IInboxDispatchStore inner, TrafficCounter counter)
    : DisposeForwarding(inner), IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private IInboxHousekeepingStore Housekeeping => (IInboxHousekeepingStore)inner;

    private IStoreHealthCheck Health => (IStoreHealthCheck)inner;

    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        inner.ClaimDueAsync(maxCount, nowUtc, lease, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct)
    {
        var error = await inner.CompleteAsync(message, triedAtUtc, ct);
        if (error is null)
        {
            counter.AddProcessed(message);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    [SuppressMessage("Naming", "CA1716", Justification = "Section 4.6 of the design fixes the parameter name error.")]
    public async ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var failed = await inner.FailAsync(message, error, triedAtUtc, nextTryAtUtc, ct);
        if (failed is null)
        {
            counter.AddFailedTry(message);
        }

        return failed;
    }

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        inner.ReleaseAsync(messages, nowUtc, ct);

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => Housekeeping.DeleteTestDataAsync(ct);

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        Housekeeping.PurgeAsync(finishedBeforeUtc, maxCount, ct);

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => Health.CheckHealthAsync(ct);
}
