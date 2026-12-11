using MsgHatch.Domain.Failures;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// A store call that hangs until its token is cancelled, as the call of a hung store does. It then gives
/// <see cref="FailureTypes.OperationCancelled"/>, as a store does for a cancelled token.
/// </summary>
public static class HungStore
{
    public static async ValueTask<Failure?> CallAsync(TaskCompletionSource started, CancellationToken ct)
    {
        started.TrySetResult();
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }

        return new Failure(FailureTypes.OperationCancelled);
    }
}
