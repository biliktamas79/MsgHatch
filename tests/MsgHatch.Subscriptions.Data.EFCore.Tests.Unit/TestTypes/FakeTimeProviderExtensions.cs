using Microsoft.Extensions.Time.Testing;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

internal static class FakeTimeProviderExtensions
{
    /// <summary>
    /// Moves the clock in steps of 1 millisecond until the call ends, so each wait of the call ends at its own time. A
    /// call that does not end within <see cref="TestHost.HangGuard"/> ends the test.
    /// </summary>
    public static async Task<T> AdvanceUntilDoneAsync<T>(this FakeTimeProvider time, Task<T> call, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        while (!call.IsCompleted)
        {
            linked.Token.ThrowIfCancellationRequested();
            time.Advance(TimeSpan.FromMilliseconds(1));
            await Task.Yield();
        }

        return await call;
    }
}
