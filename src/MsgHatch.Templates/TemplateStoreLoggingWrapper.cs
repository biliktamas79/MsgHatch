using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>
/// The logging wrapper of a template store (section 4.15). It logs the tenant of its key, which is
/// <see cref="TenantKey.None"/> for the shared store, and never the text of a template.
/// </summary>
internal sealed class TemplateStoreLoggingWrapper(
    ITemplateStore inner, TenantKey key, ILogger<TemplateStoreLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ITemplateStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.FindAsync(lookup, ct);
        LogFind(lookup, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    /// <summary>Finds a static file, and logs no name and no language, because a list of Liquid can render a payload value into a name (D614).</summary>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.FindFileAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.FindFileFailed(
                level, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.FindFileSucceeded(result.Value is not null, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }

        return result;
    }

    public string RenderVersion(long version) => inner.RenderVersion(version);

    private void LogFind(TemplateLookup lookup, FailureOr<TemplateSource?> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.FindFailed(
                level, lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.FindSucceeded(lookup.Type.Name, lookup.Part, result.Value is not null, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
    }
}
