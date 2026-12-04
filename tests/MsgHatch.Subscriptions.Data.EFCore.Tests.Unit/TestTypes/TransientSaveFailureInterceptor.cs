using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// Fails the first saves of the changes with the exception of the execution strategy of a provider for a transient
/// failure: an <see cref="InvalidOperationException"/> with the <see cref="DbUpdateException"/> inside, as Npgsql gives for
/// a serialization failure of PostgreSQL. It counts each save. Each later save runs unchanged.
/// </summary>
/// <param name="failures">The count of the first saves that fail.</param>
internal sealed class TransientSaveFailureInterceptor(int failures) : SaveChangesInterceptor
{
    private int _saves;

    public int Saves => _saves;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        Interlocked.Increment(ref _saves) <= failures
            ? throw new InvalidOperationException(
                "An exception has been raised that is likely due to a transient failure.", new DbUpdateException("could not serialize access"))
            : ValueTask.FromResult(result);
}
