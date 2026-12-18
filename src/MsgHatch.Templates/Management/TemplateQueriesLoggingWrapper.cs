using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The logging wrapper of the template queries (section 4.15, D244). It logs the tenant of its key, the message type, the
/// company id of the template scope or of the filter (D37), the language, the part, and counts, and never a template text or the
/// message of an issue.
/// </summary>
internal sealed class TemplateQueriesLoggingWrapper(
    ITemplateQueries inner, TenantKey key, ILogger<TemplateQueriesLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ITemplateQueries
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> GetTemplatesAsync(TemplateQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTemplatesAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTemplatesFailed(
                level, query.Type?.Name, query.Scope, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTemplatesSucceeded(result.Value.Count, query.Type?.Name, query.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateFile>> GetTemplateFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTemplateFileAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTemplateFileFailed(
                level, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTemplateFileSucceeded(lookup.Language, lookup.Part, result.Value.Content.Length, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TemplateSource>> GetTemplateAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTemplateAsync(lookup, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTemplateFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTemplateSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplatePartInfo>>> GetTemplatePartsAsync(MessageType? type, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTemplatePartsAsync(type, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTemplatePartsFailed(
                level, type?.Name, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTemplatePartsSucceeded(result.Value.Count, type?.Name, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CheckTemplateAsync(lookup, text, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.CheckTemplateFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.CheckTemplateSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, result.Value.Count, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplatePreview>>> PreviewTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PreviewTemplateAsync(lookup, text, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = PreviewLevelOf(result.Failure);
            logger.PreviewTemplateFailed(
                level, lookup.Type.Name, lookup.Language, lookup.Part, lookup.Scope, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.PreviewTemplateSucceeded(lookup.Type.Name, lookup.Language, lookup.Part, result.Value.Count, lookup.Scope, Tenant, elapsedMs);
        }

        return result;
    }

    /// <summary>
    /// A draft that does not render is the input of an operator, who sees a new preview after each pause in typing, not a
    /// fault of the system.
    /// </summary>
    private static LogLevel PreviewLevelOf(Failure error) =>
        error.Type == FailureTypes.TemplateInvalid ? LogLevel.Information : FailureLogLevels.For(error);
}
