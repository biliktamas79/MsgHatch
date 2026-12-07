using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// Fails the first saves of the changes with the exception of the execution strategy of a provider for a transient
/// failure: an <see cref="InvalidOperationException"/> with the <see cref="DbUpdateException"/> inside, as Npgsql gives for
/// a serialization failure of PostgreSQL. It counts each save, and notes the time of the clock at each save. Each later save
/// runs unchanged.
/// </summary>
/// <param name="failures">The count of the first saves that fail.</param>
/// <param name="time">The clock that gives the times of the saves, or null for the system clock.</param>
internal sealed class TransientSaveFailureInterceptor(int failures, TimeProvider? time = null) : SaveChangesInterceptor
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly List<DateTimeOffset> _saveTimes = [];
    private readonly TaskCompletionSource _firstSave = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Saves => _saveTimes.Count;

    /// <summary>The time of the clock at each save, in the order of the saves.</summary>
    public IReadOnlyList<DateTimeOffset> SaveTimes => _saveTimes;

    /// <summary>
    /// Completes at the first save, so a test knows that the write passed the gate of one try at a time of the store (D539).
    /// </summary>
    public Task FirstSave => _firstSave.Task;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _saveTimes.Add(_time.GetUtcNow());
        _firstSave.TrySetResult();
        return _saveTimes.Count <= failures
            ? throw new InvalidOperationException(
                "An exception has been raised that is likely due to a transient failure.", new DbUpdateException("could not serialize access"))
            : ValueTask.FromResult(result);
    }
}
