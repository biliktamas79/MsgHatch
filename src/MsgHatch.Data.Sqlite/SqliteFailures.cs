using System.Text.Json;
using Microsoft.Data.Sqlite;
using MsgHatch.Domain.Failures;
using SQLitePCL;

namespace MsgHatch.Data.Sqlite;

/// <summary>
/// The boundary of the database operations of the stores: a store returns an <see cref="Error"/>, and does not throw. A
/// SQLite failure gives an error type by its <see cref="SqliteException.SqliteErrorCode"/> (D-14 of D385): a read-only
/// database or a refused permission gives <see cref="Errors.Rejected"/>, a corrupt file or a file that is not a database
/// gives <see cref="Errors.SerializationFailed"/>, and each other code, for example a busy database after the command
/// timeout, gives <see cref="Errors.Unavailable"/>. A down state or a subscription that a person changed into an invalid value gives
/// <see cref="Errors.SerializationFailed"/>. A schema version that is newer than the code gives
/// <see cref="Errors.UnsupportedVersion"/> (D376). A cancelled token gives <see cref="Errors.OperationCancelled"/> before
/// the operation opens a connection. Microsoft.Data.Sqlite does not stop a busy wait when the token cancels, so a call
/// that waits for a busy database ends at the busy timeout. The message of each error of an exception is the name of the
/// exception type and its <see cref="SqliteException.SqliteErrorCode"/>, never the text of the exception (D490). An
/// <see cref="InvalidDataException"/> keeps its message, because the library throws it with its own text.
/// </summary>
internal static class SqliteFailures
{
    public static Error? Run(Func<Error?> operation, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return new Error(Errors.OperationCancelled);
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

    public static ErrorOr<T> Run<T>(Func<ErrorOr<T>> operation, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return new Error(Errors.OperationCancelled);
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

    private static Error? ErrorOf(Exception exception) => exception switch
    {
        SqliteException sqlite => new Error(TypeOf(sqlite), StoreErrorTexts.Of(exception, sqlite.SqliteErrorCode), exception),
        JsonException json => new Error(Errors.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        FormatException or ArgumentException => new Error(Errors.SerializationFailed, StoreErrorTexts.Of(exception), exception),
        InvalidDataException => new Error(Errors.UnsupportedVersion, exception.Message, exception),
        _ => null,
    };

    private static ErrorType TypeOf(SqliteException exception) => (exception.SqliteErrorCode & 0xFF) switch
    {
        raw.SQLITE_READONLY or raw.SQLITE_PERM or raw.SQLITE_AUTH => Errors.Rejected,
        raw.SQLITE_CORRUPT or raw.SQLITE_NOTADB => Errors.SerializationFailed,
        _ => Errors.Unavailable,
    };
}
