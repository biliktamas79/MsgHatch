using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>
/// A store call that hangs until its token is cancelled, as the call of a hung store does. It then gives
/// <see cref="Errors.OperationCancelled"/>, as a store does for a cancelled token.
/// </summary>
public static class HungStore
{
    public static async ValueTask<Error?> CallAsync(TaskCompletionSource started, CancellationToken ct)
    {
        started.TrySetResult();
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }

        return new Error(Errors.OperationCancelled);
    }
}
