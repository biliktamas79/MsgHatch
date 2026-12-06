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
    : ITemplateStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.FindAsync(lookup, ct);
        LogFind(lookup, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    public string RenderVersion(long version) => inner.RenderVersion(version);

    private void LogFind(TemplateLookup lookup, ErrorOr<TemplateSource?> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.FindFailed(
                level, lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Error.Type.Code,
                result.Error.Type.Name, result.Error.Message, result.Error.Exception);
        }
        else
        {
            logger.FindSucceeded(lookup.Type.Name, lookup.Part, result.Value is not null, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
    }
}
