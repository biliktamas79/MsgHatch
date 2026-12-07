using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// Holds each save of the changes until the test calls <see cref="Release"/>, so the write stays inside its transaction
/// and inside the gate of one try at a time of the store (D539). The hold ends with a <see cref="TimeoutException"/> after
/// <see cref="TestHost.HangGuard"/>, so a test that fails before its release does not keep the gate of the process.
/// </summary>
internal sealed class HoldingSaveInterceptor : SaveChangesInterceptor
{
    private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when a save waits for <see cref="Release"/>.</summary>
    public Task Held => _held.Task;

    public void Release() => _released.TrySetResult();

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _held.TrySetResult();
        await _released.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, cancellationToken);
        return result;
    }
}
