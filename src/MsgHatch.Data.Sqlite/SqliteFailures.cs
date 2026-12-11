using System.Text.Json;
using Microsoft.Data.Sqlite;
using MsgHatch.Domain.Failures;
using SQLitePCL;

namespace MsgHatch.Data.Sqlite;

/// <summary>
/// The boundary of the database operations of the stores: a store returns a <see cref="Failure"/>, and does not throw. A
/// SQLite failure gives an error type by its <see cref="SqliteException.SqliteErrorCode"/> (D-14 of D385): a read-only
/// database or a refused permission gives <see cref="FailureTypes.Rejected"/>, a corrupt file or a file that is not a database
/// gives <see cref="FailureTypes.SerializationFailed"/>, and each other code, for example a busy database after the command
/// timeout, gives <see cref="FailureTypes.Unavailable"/>. A down state or a subscription that a person changed into an invalid value gives
/// <see cref="FailureTypes.SerializationFailed"/>. A schema version that is newer than the code gives
/// <see cref="FailureTypes.UnsupportedVersion"/> (D376). A cancelled token gives <see cref="FailureTypes.OperationCancelled"/> before
/// the operation opens a connection. Microsoft.Data.Sqlite does not stop a busy wait when the token cancels, so a call
/// that waits for a busy database ends at the busy timeout. The message of each error of an exception is the name of the
/// exception type and its <see cref="SqliteException.SqliteErrorCode"/>, never the text of the exception (D490). An
/// <see cref="InvalidDataException"/> keeps its message, because the library throws it with its own text.
/// </summary>
internal static class SqliteFailures
{
    public static Failure? Run(Func<Failure?> operation, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return new Failure(FailureTypes.OperationCancelled);
        }

        try
        {
            return operation();
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    public static FailureOr<T> Run<T>(Func<FailureOr<T>> operation, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return new Failure(FailureTypes.OperationCancelled);
        }

        try
        {
            return operation();
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    private static Failure? ErrorOf(Exception exception) => exception switch
    {
        SqliteException sqlite => new Failure(TypeOf(sqlite), StoreErrorTexts.Of(exception, sqlite.SqliteErrorCode), exception),
        JsonException json => new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        FormatException or ArgumentException => new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.Of(exception), exception),
        InvalidDataException => new Failure(FailureTypes.UnsupportedVersion, exception.Message, exception),
        _ => null,
    };

    private static FailureType TypeOf(SqliteException exception) => (exception.SqliteErrorCode & 0xFF) switch
    {
        raw.SQLITE_READONLY or raw.SQLITE_PERM or raw.SQLITE_AUTH => FailureTypes.Rejected,
        raw.SQLITE_CORRUPT or raw.SQLITE_NOTADB => FailureTypes.SerializationFailed,
        _ => FailureTypes.Unavailable,
    };
}
