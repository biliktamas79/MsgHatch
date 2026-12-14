using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The logging wrapper of the traffic queries of one key (section 4.15, D344). It logs the count of the scopes, the start
/// and the end of each watch at the Debug level, and each error item. It never logs a second.
/// </summary>
internal sealed class TrafficQueriesLoggingWrapper(
    ITrafficQueries inner, TenantKey key, ILogger<TrafficQueriesLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), ITrafficQueries
{
    public static ITrafficQueries Wrap(IServiceProvider tenantServices, TenantKey key, ITrafficQueries inner) =>
        new TrafficQueriesLoggingWrapper(
            inner, key, Loggers.For<TrafficQueriesLoggingWrapper>(tenantServices), tenantServices.GetRequiredService<TimeProvider>());

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetScopesAsync(ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            LogFailed(nameof(GetScopesAsync), key.Tenant?.Value, company: null, result.Failure, elapsedMs);
        }
        else
        {
            logger.ReadSucceeded(nameof(GetScopesAsync), key.Tenant?.Value, result.Value.Count, elapsedMs);
        }

        return result;
    }

    public async IAsyncEnumerable<FailureOr<TrafficSecond>> WatchAsync(
        string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var seconds = 0;
        logger.WatchStarted(tenant, company);
        try
        {
            await foreach (var item in inner.WatchAsync(tenant, company, ct))
            {
                if (item.IsFailure)
                {
                    LogFailed(nameof(WatchAsync), tenant, company, item.Failure, time.GetElapsedTime(started).TotalMilliseconds);
                }
                else
                {
                    seconds++;
                }

                yield return item;
            }
        }
        finally
        {
            var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
            logger.WatchEnded(tenant, company, seconds, elapsedMs);
        }
    }

    private void LogFailed(string operation, string? tenant, string? company, Failure error, double elapsedMs)
    {
        var level = FailureLogLevels.For(error);
        logger.OperationFailed(level, operation, tenant, company, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
    }
}
