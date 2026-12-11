using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The work of the inbox loop: it claims the received messages, and runs the steps 2 to 6 for each one in its own DI
/// scope, with the tenant of the message (section 4.8, D126, D130). It is the outer boundary of the consumer code of
/// the pipeline, so an exception of a router or a loader fails the message with <see cref="FailureTypes.Exception"/>, and the
/// log event 1401 has the exception (D368). The work of a message with a stored trace context runs in the logger scope
/// <c>LinkedTraceId</c> (D454).
/// </summary>
internal sealed class InboxWork(
    IInboxDispatchStore store, IServiceScopeFactory scopes, FrozenDictionary<MessageType, IMessageHandler> handlers,
    DispatchOptions options, IOptionsMonitor<RetryOptions> retryOptions, TimeProvider time, ILogger logger)
    : IDispatchWork<ReceivedMessage>
{
    public DispatchTopic Topic => DispatchTopic.Inbox;

    public ChannelDown? Down => null;

    public ValueTask BeforeClaimAsync(CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask BeforeBatchAsync(CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimAsync(int maxCount, DateTime nowUtc, CancellationToken ct) =>
        store.ClaimDueAsync(maxCount, nowUtc, options.Lease, ct);

    public DateTime? AfterClaim(ClaimResult<ReceivedMessage> result) => result.NextDueAtUtc;

    public DateTime? LeaseUntilUtcOf(ReceivedMessage message) => message.Delivery.LeaseUntilUtc;

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        store.ReleaseAsync(messages, nowUtc, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ItemResult> ProcessAsync(ReceivedMessage message, CancellationToken recordCt, CancellationToken ct)
    {
        using var linkedTrace = LinkedTraceScope.Begin(logger, message.TraceParent);
        try
        {
            if (ClaimLimit.IsReached(message.Delivery))
            {
                return await EndByTheClaimLimitAsync(message, recordCt);
            }

            var processed = await RunPipelineAsync(message, ct);
            if (IsStoppedByTheHost(processed, ct))
            {
                return ItemResult.None;
            }

            LogWhenThrown(message, processed.Failure);
            return await RecordAsync(message, processed.Failure, recordCt);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ItemResult.None;
        }
        catch (Exception exception)
        {
            LogException(message, exception);
            return ItemResult.None;
        }
    }

    /// <summary>Fails a message at the claim limit with no pipeline run and no next try, and logs the event 1412 (D514).</summary>
    private async ValueTask<ItemResult> EndByTheClaimLimitAsync(ReceivedMessage message, CancellationToken recordCt)
    {
        var text = $"{FailureTypes.TooManyClaims.Name}: {ClaimLimit.TextOf(message.Delivery)}";
        var failed = await store.FailAsync(message, text, time.GetUtcNowDateTime(), nextTryAtUtc: null, recordCt);
        LogWhenTheLeaseIsLost(message, failed);
        if (failed is not null)
        {
            return ItemResult.None;
        }

        logger.ReceivedMessageEndedByTheClaimLimit(
            message.Delivery.Id, message.Type.Name, message.Tenant?.Value, message.Flags, message.Delivery.ClaimCount,
            message.Delivery.TryCount);
        return new ItemResult(ItemOutcome.Failed, GiveAtUtc: null);
    }

    private void LogWhenThrown(ReceivedMessage message, Failure? error)
    {
        if (error is { Exception: { } exception } && error.Type == FailureTypes.Exception)
        {
            LogException(message, exception);
        }
    }

    private void LogException(ReceivedMessage message, Exception exception) =>
        logger.ReceivedMessageFailed(
            message.Delivery.Id, message.Type.Name, message.Tenant?.Value, message.Flags, FailureTypes.Exception.Code,
            FailureTypes.Exception.Name, exception);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<FailureOr<NotificationResult>> RunPipelineAsync(ReceivedMessage message, CancellationToken ct)
    {
        if (!handlers.TryGetValue(message.Type, out var handler))
        {
            return new Failure(FailureTypes.NotFound, $"The message type {message.Type.Name} of the received message {message.Delivery.Id:D} is not registered. Register it with AddMessage.");
        }

        await using var scope = scopes.CreateAsyncScope();
        return await Boundary.RunAsync(() => handler.ProcessAsync(message, scope.ServiceProvider, ct), ct);
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<ItemResult> RecordAsync(ReceivedMessage message, Failure? error, CancellationToken recordCt)
    {
        var triedAtUtc = time.GetUtcNowDateTime();
        if (error is null)
        {
            // The record token, not ct, on purpose (D383): the stop of the host must not cancel the record of a finished send or pipeline.
            var completed = await store.CompleteAsync(message, triedAtUtc, recordCt);
            LogWhenTheLeaseIsLost(message, completed);
            return completed is null ? new ItemResult(ItemOutcome.Succeeded, GiveAtUtc: null) : ItemResult.None;
        }

        var nextTryAtUtc = NextTryAtUtc(message, error, triedAtUtc);
        // The record token, not ct, on purpose (D383): the stop of the host must not cancel the record of a finished send or pipeline.
        var failed = await store.FailAsync(message, TextOf(error), triedAtUtc, nextTryAtUtc, recordCt);
        LogWhenTheLeaseIsLost(message, failed);
        return failed is null
            ? new ItemResult(nextTryAtUtc is null ? ItemOutcome.Failed : ItemOutcome.Retried, nextTryAtUtc)
            : ItemResult.None;
    }

    private void LogWhenTheLeaseIsLost(ReceivedMessage message, Failure? recorded)
    {
        if (recorded?.Type == FailureTypes.Conflict)
        {
            logger.ReceivedMessageLeaseLost(message.Delivery.Id, message.Type.Name, message.Tenant?.Value, message.Flags);
        }
    }

    private DateTime? NextTryAtUtc(ReceivedMessage message, Failure error, DateTime triedAtUtc)
    {
        var tryNumber = message.Delivery.TryCount + 1;
        return error.Type.IsTransient && tryNumber < message.Delivery.MaxTryCount
            ? RetrySchedule.NextTryAtUtc(message.Delivery.Id, tryNumber, triedAtUtc, retryOptions.Get(OptionNames.Inbox), error.RetryAfter)
            : null;
    }

    private static bool IsStoppedByTheHost(FailureOr<NotificationResult> processed, CancellationToken ct) =>
        processed.IsFailure && processed.Failure.Type == FailureTypes.OperationCancelled && ct.IsCancellationRequested;

    private static string TextOf(Failure error) => error.Message is null ? error.Type.Name : $"{error.Type.Name}: {error.Message}";
}
