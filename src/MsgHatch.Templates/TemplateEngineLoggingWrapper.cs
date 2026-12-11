using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>
/// The logging wrapper of the template engine of one key (section 4.15). It logs the tenant of its key and the company id of
/// the template scope (D37), and never an address, a payload value, or rendered text.
/// </summary>
/// <typeparam name="TPayload">The type of the template payload.</typeparam>
internal sealed class TemplateEngineLoggingWrapper<TPayload>(
    ITemplateEngine<TPayload> inner, TenantKey key, ILogger<TemplateEngineLoggingWrapper<TPayload>> logger, TimeProvider time)
    : ITemplateEngine<TPayload>
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<ITemplate<TPayload>>> PrepareAsync(TemplateRequest request, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PrepareAsync(request, ct);
        LogPrepare(request, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CheckAsync(lookup, text, ct);
        LogCheck(lookup, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<string>> RenderAsync(TemplateLookup lookup, string text, TPayload payload, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.RenderAsync(lookup, text, payload, ct);
        LogRender(lookup, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    private void LogRender(TemplateLookup lookup, FailureOr<string> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = CheckLevelOf(result.Failure);
            logger.RenderDraftFailed(
                level, lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.RenderDraftSucceeded(lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
    }

    private void LogCheck(TemplateLookup lookup, FailureOr<IReadOnlyList<TemplateIssue>> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = CheckLevelOf(result.Failure);
            logger.CheckFailed(
                level, lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message);
        }
        else if (result.Value.Count > 0)
        {
            logger.CheckFoundIssues(lookup.Type.Name, lookup.Part, result.Value.Count, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
        else
        {
            logger.CheckSucceeded(lookup.Type.Name, lookup.Part, lookup.Scope, key.Tenant?.Value, elapsedMs);
        }
    }

    /// <summary>
    /// A text that the check or the render of a draft rejects is an expected answer to the input of an operator, not a fault of
    /// the system.
    /// </summary>
    private static LogLevel CheckLevelOf(Failure error) =>
        error.Type == FailureTypes.TemplateInvalid ? LogLevel.Information : FailureLogLevels.For(error);

    private void LogPrepare(TemplateRequest request, FailureOr<ITemplate<TPayload>> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = LevelOf(request, result.Failure);
            logger.PrepareFailed(
                level, request.Type.Name, request.Part, request.Scope, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.PrepareSucceeded(request.Type.Name, request.Part, request.Scope, key.Tenant?.Value, elapsedMs);
        }
    }

    private static LogLevel LevelOf(TemplateRequest request, Failure error) =>
        request.Optional && error.Type == FailureTypes.NotFound ? LogLevel.Debug : FailureLogLevels.For(error);
}
