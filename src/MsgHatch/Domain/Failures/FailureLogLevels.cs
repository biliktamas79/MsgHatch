using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Failures;

/// <summary>
/// The log level of a failed call of a logging wrapper (section 4.15). Each wrapper of the library uses it, and a
/// wrapper of another package can use it to log with the same levels.
/// </summary>
public static class FailureLogLevels
{
    /// <summary>Gives the log level of an error.</summary>
    /// <param name="failure">The failure of the failed call.</param>
    /// <returns>Information for a cancelled operation, Warning for a transient error, and Error for any other failure.</returns>
    public static LogLevel For(Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure.Type == FailureTypes.OperationCancelled ? LogLevel.Information
            : failure.Type.IsTransient ? LogLevel.Warning
            : LogLevel.Error;
    }
}
