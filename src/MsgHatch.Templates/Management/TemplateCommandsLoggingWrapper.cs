using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The logging wrapper of the template commands (section 4.15, D244). It logs the tenant of its key, the message type, the
/// company id of the template scope (D37), the language, the part, and the version, and never a template text.
/// </summary>
internal sealed class TemplateCommandsLoggingWrapper(
    ITemplateCommands inner, TenantKey key, ILogger<TemplateCommandsLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ITemplateCommands
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateEntry>> SaveTemplateAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveTemplateAsync(lookup, text, expectedVersion, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveTemplateFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.SaveTemplateSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, result.Value.Version, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteTemplateAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.DeleteTemplateAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.DeleteTemplateSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.DeleteTemplateFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, error.Type.Code, error.Type.Name,
                error.Message);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateEntry>> SaveTemplateFileAsync(TemplateLookup lookup, ReadOnlyMemory<byte> content, long expectedVersion, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveTemplateFileAsync(lookup, content, expectedVersion, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SaveTemplateFileFailed(
                level, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.SaveTemplateFileSucceeded(lookup.Language, lookup.Part, content.Length, result.Value.Version, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteTemplateFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.DeleteTemplateFileAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.DeleteTemplateFileSucceeded(lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.DeleteTemplateFileFailed(
                level, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }

        return error;
    }
}
