using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// Fails each <c>UPDATE</c> command with the <see cref="SqliteException"/> of a locked database, as another database
/// gives a deadlock or a timeout in a transaction. It counts the failed updates. Each other command runs unchanged.
/// </summary>
internal sealed class FailingUpdateInterceptor : DbCommandInterceptor
{
    private const int _sqliteBusy = 5;

    private int _updates;

    public int Updates => _updates;

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        command.CommandText.StartsWith("UPDATE", StringComparison.Ordinal) ? throw Failure() : ValueTask.FromResult(result);

    private SqliteException Failure()
    {
        Interlocked.Increment(ref _updates);
        return new SqliteException("database is locked", _sqliteBusy);
    }
}
