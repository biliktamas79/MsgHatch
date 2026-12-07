using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// Fails the first save of the changes with the exception of the execution strategy of a provider for a transient failure.
/// Then it fails the first read after that save with the <see cref="SqliteException"/> of a locked database, as SQL Server
/// gives a deadlock to the check of the rules that follows a failed try. It counts the saves and the failed reads. Each
/// later save and read runs unchanged.
/// </summary>
internal sealed class FailingCheckAfterFailedSaveInterceptor : DbCommandInterceptor, ISaveChangesInterceptor
{
    private const int _sqliteBusy = 5;

    private int _saves;
    private int _failedChecks;

    public int Saves => _saves;

    public int FailedChecks => _failedChecks;

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        Interlocked.Increment(ref _saves) == 1
            ? throw new InvalidOperationException(
                "An exception has been raised that is likely due to a transient failure.", new DbUpdateException("could not serialize access"))
            : ValueTask.FromResult(result);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
        Volatile.Read(ref _saves) == 1 && Interlocked.CompareExchange(ref _failedChecks, 1, 0) == 0
            ? throw new SqliteException("database is locked", _sqliteBusy)
            : ValueTask.FromResult(result);
}
