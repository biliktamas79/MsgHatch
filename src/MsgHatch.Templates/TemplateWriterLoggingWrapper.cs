using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>
/// The logging wrapper of a writable template store (section 4.15, D218). It reads through the logging wrapper of the
/// store, and logs each save and each delete at the Information level, and each list at the Debug level. It logs the
/// tenant of its key, and never the text of a template.
/// </summary>
internal sealed class TemplateWriterLoggingWrapper(
    ITemplateStore store, ITemplateWriter writer, TenantKey key, ILogger<TemplateStoreLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(store), ITemplateStore, ITemplateWriter
{
    public ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct) => store.FindAsync(lookup, ct);

    public ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct) => store.FindFileAsync(lookup, ct);

    public string RenderVersion(long version) => store.RenderVersion(version);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> ListAsync(TemplateQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await writer.ListAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.ListFailed(level, query.Type?.Name, query.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.ListSucceeded(result.Value.Count, query.Type?.Name, query.Scope, key.Tenant?.Value, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateEntry>> SaveAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await writer.SaveAsync(lookup, text, expectedVersion, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.SaveSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, result.Value.Version, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateEntry>> SaveFileAsync(TemplateLookup lookup, ReadOnlyMemory<byte> content, long expectedVersion, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await writer.SaveFileAsync(lookup, content, expectedVersion, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveFileFailed(
                level, lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.SaveFileSucceeded(lookup.Language, lookup.Part, result.Value.Version, content.Length, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await writer.DeleteFileAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.DeleteFileSucceeded(lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.DeleteFileFailed(
                level, lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, error.Type.Code, error.Type.Name,
                error.Message, error.Exception);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await writer.DeleteAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.DeleteSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.DeleteFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, error.Type.Code, error.Type.Name,
                error.Message, error.Exception);
        }

        return error;
    }
}
