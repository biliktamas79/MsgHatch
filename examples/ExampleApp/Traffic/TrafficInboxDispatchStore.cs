using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;

namespace ExampleApp.Traffic;

/// <summary>
/// The traffic wrapper of the inbox dispatch store (D337). Each member calls the inner store, and returns its result with
/// no change. A completed message and a failed try count after the inner store returns no error.
/// </summary>
/// <param name="inner">The inbox dispatch store of the host.</param>
/// <param name="counter">The traffic counter.</param>
public sealed class TrafficInboxDispatchStore(IInboxDispatchStore inner, TrafficCounter counter) : IInboxDispatchStore
{
    /// <inheritdoc/>
    public ValueTask<ErrorOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        inner.ClaimDueAsync(maxCount, nowUtc, lease, ct);

    /// <inheritdoc/>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Error?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct)
    {
        var error = await inner.CompleteAsync(message, triedAtUtc, ct);
        if (error is null)
        {
            counter.AddProcessed(message);
        }

        return error;
    }

    /// <inheritdoc/>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    [SuppressMessage("Naming", "CA1716", Justification = "Section 4.6 of the design fixes the parameter name error.")]
    public async ValueTask<Error?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var failed = await inner.FailAsync(message, error, triedAtUtc, nextTryAtUtc, ct);
        if (failed is null)
        {
            counter.AddFailedTry(message);
        }

        return failed;
    }

    /// <inheritdoc/>
    public ValueTask<ErrorOr<int>> DeleteTestDataAsync(CancellationToken ct) => inner.DeleteTestDataAsync(ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        inner.PurgeAsync(finishedBeforeUtc, maxCount, ct);
}
