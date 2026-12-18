using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The logging wrapper of the attachment store (section 4.15). It logs the key, the tenant id, and the size of a file,
/// and never the content. A key of a day holds no file name, and the key of a static version holds the language and the
/// name of a static file of the template folders, which a template store has (D615).
/// </summary>
internal sealed class AttachmentStoreLoggingWrapper(IAttachmentStore inner, ILogger<AttachmentStoreLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), IAttachmentStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveAsync(createdAtUtc, tenant, content, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        var tenantId = tenant?.Value;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveFailed(
                level, tenantId, content.Length, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.SaveSucceeded(tenantId, content.Length, result.Value, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<string>> SaveStaticAsync(AttachmentSource source, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveStaticAsync(source, content, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        var tenantId = source?.Tenant?.Value;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveStaticFailed(
                level, tenantId, content.Length, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.SaveStaticSucceeded(tenantId, content.Length, result.Value, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.OpenReadAsync(key, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            var loggedKey = KeyOrInvalid(key, result.Failure);
            logger.OpenReadFailed(
                level, loggedKey, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.OpenReadSucceeded(key, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeletedAttachments>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PurgeAsync(cutoffUtc, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.PurgeFailed(
                level, cutoffUtc, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message,
                result.Failure.Exception);
        }
        else
        {
            logger.PurgeSucceeded(cutoffUtc, result.Value.Days, result.Value.StaticVersions, elapsedMs);
        }

        return result;
    }

    /// <summary>The key of a failed open, or a fixed text for a key of another pattern, which can come from a changed row.</summary>
    private static string KeyOrInvalid(string key, Failure error) => error.Type == FailureTypes.ValidationFailed ? "(a key of another pattern)" : key;
}
