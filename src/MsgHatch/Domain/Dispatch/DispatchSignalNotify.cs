using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Dispatch;

/// <summary>The notify of a change that the store already holds, which never fails the change (D469).</summary>
internal static class DispatchSignalNotify
{
    /// <summary>
    /// Notifies a topic, and gives a failure as an error: the error of <see cref="IDispatchSignal.NotifyAsync"/>,
    /// <see cref="FailureTypes.OperationCancelled"/> for a cancel of <paramref name="ct"/>, or <see cref="Boundary.FailureOf"/> for each
    /// other exception.
    /// </summary>
    public static async ValueTask<Failure?> NotifySafelyAsync(this IDispatchSignal signal, DispatchTopic topic, CancellationToken ct)
    {
        try
        {
            return await signal.NotifyAsync(topic, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new Failure(FailureTypes.OperationCancelled);
        }
        catch (Exception exception)
        {
            return Boundary.FailureOf(exception);
        }
    }
}
