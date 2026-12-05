using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>Shared by the tests of the logger scope <c>LinkedTraceId</c> (D454): the pairs of the scopes of a log record.</summary>
public static class LinkedTrace
{
    public static string[] Of(string traceId) => [$"LinkedTraceId={traceId}"];

    /// <summary>The pairs of each scope of the record as <c>Key=Value</c>. A scope that is not a list of pairs fails the cast.</summary>
    public static string[] ScopeOf(FakeLogRecord record) =>
        [.. record.Scopes.SelectMany(static scope => (IEnumerable<KeyValuePair<string, object?>>)scope!).Select(static pair => $"{pair.Key}={pair.Value}")];

    /// <summary>A logger of the host, for a double that logs inside the work of a message.</summary>
    public static ILogger HostLogger(IServiceProvider provider) =>
        ((ILoggerFactory)provider.GetService(typeof(ILoggerFactory))!).CreateLogger("Host");
}
