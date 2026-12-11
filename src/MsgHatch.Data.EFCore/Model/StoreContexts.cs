using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MsgHatch.Data.EFCore.Providers;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.EFCore.Model;

/// <summary>
/// The boundary of the database operations of an EF Core store: each operation gets its own context from the pooled
/// factory (D130), and returns a <see cref="Failure"/> in place of an exception. A cancelled token gives
/// <see cref="FailureTypes.OperationCancelled"/>, also when the provider reports the cancel as a database exception, as
/// SqlClient does with the number 0 (E-4 of D385). Then the classifiers of the host, the dialect of the provider package,
/// and the built-in mapping classify the exception, and the first result that is not null wins (D141, D322). The built-in
/// mapping gives <see cref="FailureTypes.Unavailable"/> for a database failure, and for an
/// <see cref="InvalidOperationException"/> with no inner exception, as SqlClient gives for a timeout of its connection
/// pool (E-5 of D385), or with a database exception inside, as the execution strategy of a provider gives for a transient
/// failure. It gives <see cref="FailureTypes.SerializationFailed"/> for a stored value that a person changed into an
/// invalid value. A provider that is not relational gives <see cref="FailureTypes.NotFound"/> (D175, D318). The message of each
/// error of an exception is the name of the exception type and the code of the database exception inside it, which the
/// dialect gives, or with no dialect its SQLSTATE (D490).
/// </summary>
/// <typeparam name="TContext">The context of the store.</typeparam>
/// <param name="factory">The pooled factory of the contexts.</param>
/// <param name="classifiers">The exception classifiers of the host, in the order of their registration, or null for none.</param>
internal sealed class StoreContexts<TContext>(IDbContextFactory<TContext> factory, IEnumerable<IExceptionClassifier<TContext>>? classifiers)
    where TContext : DbContext
{
    private readonly IExceptionClassifier<TContext>[] _classifiers = [.. classifiers ?? []];

    public async ValueTask<FailureOr<T>> RunAsync<T>(Func<TContext, ValueTask<FailureOr<T>>> operation, CancellationToken ct)
    {
        IEntityFrameworkStoreDialect? dialect = null;
        try
        {
            await using var context = await factory.CreateDbContextAsync(ct);
            dialect = StoreOptionsExtension.Of(context).Dialect;
            return context.Database.IsRelational()
                ? await operation(context)
                : new Failure(FailureTypes.NotFound, $"The EF Core stores need a relational provider, and {context.Database.ProviderName} is not relational.");
        }
        catch (Exception exception) when (ct.IsCancellationRequested && (exception is OperationCanceledException || DatabaseExceptionOf(exception) is not null))
        {
            return new Failure(FailureTypes.OperationCancelled);
        }
        catch (Exception exception) when (ErrorOf(exception, dialect) is { } error)
        {
            return error;
        }
    }

    public async ValueTask<Failure?> RunAsync(Func<TContext, ValueTask<Failure?>> operation, CancellationToken ct)
    {
        var result = await RunAsync<bool>(async context => await operation(context) is { } error ? error : true, ct);
        return result.Failure;
    }

    private Failure? ErrorOf(Exception exception, IEntityFrameworkStoreDialect? dialect) =>
        (_classifiers.Classify(exception) ?? DialectErrorTypeOf(exception, dialect)) is { } type
            ? new Failure(type, MessageOf(exception, dialect), exception)
            : BuiltInErrorOf(exception, dialect);

    private static FailureType? DialectErrorTypeOf(Exception exception, IEntityFrameworkStoreDialect? dialect) =>
        dialect is not null && DatabaseExceptionOf(exception) is { } databaseException ? dialect.FailureTypeOf(databaseException) : null;

    private static DbException? DatabaseExceptionOf(Exception? exception) => exception switch
    {
        null => null,
        DbException databaseException => databaseException,
        _ => DatabaseExceptionOf(exception.InnerException),
    };

    // ponytail: an InvalidOperationException of a defect of EF Core also gives Unavailable, as the timeout of the pool does; an interceptor of the failed opens if the two must differ
    private static Failure? BuiltInErrorOf(Exception exception, IEntityFrameworkStoreDialect? dialect) => exception switch
    {
        DbException or DbUpdateException or RetryLimitExceededException or TimeoutException
            or InvalidOperationException { InnerException: null or DbException or DbUpdateException } =>
            new Failure(FailureTypes.Unavailable, MessageOf(exception, dialect), exception),
        JsonException json => new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        FormatException or ArgumentException => new Failure(FailureTypes.SerializationFailed, MessageOf(exception, dialect), exception),
        _ => null,
    };

    private static string MessageOf(Exception exception, IEntityFrameworkStoreDialect? dialect) =>
        StoreErrorTexts.Of(exception, DatabaseExceptionOf(exception) is { } databaseException ? CodeOf(databaseException, dialect) : null);

    private static string? CodeOf(DbException exception, IEntityFrameworkStoreDialect? dialect) =>
        dialect is null ? exception.SqlState : dialect.ErrorCodeOf(exception);
}
