namespace MsgHatch.Domain.Failures;

/// <summary>
/// The outer boundary of a public entry point (section 4.12): it turns a cancellation into
/// <see cref="FailureTypes.OperationCancelled"/>, and an unexpected exception of consumer code into <see cref="FailureTypes.Exception"/>
/// with the name of the exception type as its message (D368).
/// </summary>
internal static class Boundary
{
    public static ValueTask<FailureOr<T>> RunAsync<T>(Func<ValueTask<FailureOr<T>>> run, CancellationToken ct) =>
        RunAsync(static run => run(), run, ct);

    /// <summary>Runs <paramref name="run"/> with <paramref name="state"/>, so that a caller with a static lambda allocates no closure.</summary>
    public static async ValueTask<FailureOr<T>> RunAsync<T, TState>(Func<TState, ValueTask<FailureOr<T>>> run, TState state, CancellationToken ct)
    {
        try
        {
            return await run(state);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new Failure(FailureTypes.OperationCancelled);
        }
        catch (Exception exception)
        {
            return FailureOf(exception);
        }
    }

    /// <summary>
    /// The error of an exception of host code (D368). The text of the exception can have a payload value, for example an
    /// email address, and the stored tries keep the message, so the message is only the name of the exception type.
    /// </summary>
    public static Failure FailureOf(Exception exception) => new(FailureTypes.Exception, exception.GetType().Name, exception);
}
