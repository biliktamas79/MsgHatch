using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MsgHatch.Domain.Tests.Performance;

/// <summary>
/// A logger provider that takes the scopes of the logger factory, as the OpenTelemetry provider and Serilog do, and
/// writes no record. So a benchmark with it measures the logger scope <c>LinkedTraceId</c> of each message (D454) with no
/// cost of a record.
/// </summary>
public sealed class ScopeLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
    }

    public void Dispose()
    {
    }
}
