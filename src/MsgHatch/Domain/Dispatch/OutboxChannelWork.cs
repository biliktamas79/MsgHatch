using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The work of the outbox loop of one channel: it claims the messages of the channel, and publishes each claimed
/// message with the transport of the channel (section 4.8, publishing). It upgrades a message of an old envelope version
/// before the send, and records the try of the claimed message (section 4.13). It creates no DI scope (D130). It counts
/// the transient errors in a row of its transport, marks the channel down for all publisher instances at the threshold,
/// and runs the health check of a down channel (D86, D106). The work of a message with a stored trace context runs in
/// the logger scope <c>LinkedTraceId</c> (D454). A message whose lease minus the margin ended before the send gets no
/// transport call and no try (D512).
/// </summary>
// ponytail: fixed check interval, a growing interval if long outages need it
internal sealed class OutboxChannelWork(
    ITransport transport, IOutboxDispatchStore store, IChannelStateStore channelStates, FrozenDictionary<string, IEnvelopeUpgrade> upgrades,
    DispatchOptions options, ChannelDownOptions downOptions, TestDeliveryOptions testDelivery, IOptionsMonitor<RetryOptions> retryOptions,
    TimeProvider time, MsgHatchMetrics metrics, ILogger logger, ProviderAnswer answer)
    : IDispatchWork<OutgoingMessage>
{
    private const int _maxKeptTries = 256;

    private readonly LeaseEnds _leaseEnds = new(options, time);
    private readonly Lock _keptTriesLock = new();
    private readonly Dictionary<Guid, PublishTry> _keptTries = [];
    private int _keptTryCount;
    private volatile ChannelDown? _down;
    private volatile bool _lastClaimWasDown;
    private int _errorsInARow;

    public DispatchTopic Topic { get; } = DispatchTopic.ForChannel(transport.Channel);

    public ChannelId Channel => transport.Channel;

    public ChannelDown? Down => _down;

    /// <summary>True when the last claim of the loop gave a down state, for the gauge <c>msghatch.channel.down</c>.</summary>
    public bool LastClaimWasDown => _lastClaimWasDown;

    public async ValueTask BeforeClaimAsync(CancellationToken ct)
    {
        if (_down is { } down)
        {
            await CheckWhenDueAsync(down, ct);
        }
    }

    public async ValueTask BeforeBatchAsync(CancellationToken ct)
    {
        var downChannels = await channelStates.GetDownChannelsAsync(ct);
        if (downChannels.IsSuccess && downChannels.Value.FirstOrDefault(down => down.Channel == transport.Channel) is { } down)
        {
            await CheckWhenDueAsync(down, ct);
        }
    }

    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimAsync(int maxCount, DateTime nowUtc, CancellationToken ct) =>
        store.ClaimDueAsync(transport.Channel, maxCount, nowUtc, options.Lease, ct);

    public DateTime? AfterClaim(ClaimResult<OutgoingMessage> result)
    {
        if (_down is not null && result.Down is null)
        {
            Volatile.Write(ref _errorsInARow, downOptions.ErrorThreshold - 1);
        }

        _down = result.Down;
        _lastClaimWasDown = result.Down is not null;
        return result.Down switch
        {
            null => result.NextDueAtUtc,
            { Reason: ChannelDownReason.Errors } down => down.NextCheckAtUtc,
            _ => null,
        };
    }

    public DateTime? LeaseUntilUtcOf(OutgoingMessage message) => message.Delivery.LeaseUntilUtc;

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        store.ReleaseAsync(messages, nowUtc, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ItemResult> ProcessAsync(OutgoingMessage message, CancellationToken recordCt, CancellationToken ct)
    {
        using var linkedTrace = LinkedTraceScope.Begin(logger, message.TraceParent);
        try
        {
            return _down is null ? await PublishAsync(message, recordCt, ct) : await ReleaseNotStartedAsync(message, recordCt);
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

    /// <summary>
    /// Releases one claimed message that the work does not start: a message of a down channel, and a message whose lease
    /// minus the margin ended before its send. So its claim does not count for the claim limit (D516). The result of the
    /// store does not matter, and no topic gets a notify: a failed release leaves the message to the end of its lease.
    /// </summary>
    private async ValueTask<ItemResult> ReleaseNotStartedAsync(OutgoingMessage message, CancellationToken recordCt)
    {
        // The record token, not ct, on purpose (D383): the stop of the host must not cancel the release.
        await store.ReleaseAsync([message], time.GetUtcNowDateTime(), recordCt);
        return ItemResult.None;
    }

    private void LogException(OutgoingMessage message, Exception exception)
    {
        var target = TargetLogIds.Of(message.Target);
        logger.OutgoingMessageFailed(
            message.Delivery.Id, message.SourceMessageId, message.Type.Name, message.Channel.Name, message.Tenant?.Value, target.UserId,
            target.CompanyId, message.Flags, FailureTypes.Exception.Code, FailureTypes.Exception.Name, exception);
    }

    private async ValueTask CheckWhenDueAsync(ChannelDown down, CancellationToken ct)
    {
        var nowUtc = time.GetUtcNowDateTime();
        if (IsCheckDue(down, nowUtc) && await TryStartCheckAsync(nowUtc, ct) && await CheckProviderAsync(ct) is null)
        {
            await MarkUpAsync(down, nowUtc, ct);
        }
    }

    private async ValueTask<Failure?> CheckProviderAsync(CancellationToken ct)
    {
        try
        {
            return await transport.CheckHealthAsync(ct);
        }
        finally
        {
            answer.Record();
        }
    }

    private static bool IsCheckDue(ChannelDown down, DateTime nowUtc) =>
        down.Reason == ChannelDownReason.Errors && down.NextCheckAtUtc <= nowUtc;

    private async ValueTask<bool> TryStartCheckAsync(DateTime nowUtc, CancellationToken ct) =>
        await channelStates.TryStartChannelCheckAsync(transport.Channel, nowUtc, nowUtc + downOptions.CheckInterval, ct)
            is { IsSuccess: true, Value: true };

    private async ValueTask MarkUpAsync(ChannelDown down, DateTime nowUtc, CancellationToken ct)
    {
        var up = await channelStates.SetChannelUpAsync(transport.Channel, ChannelDownReason.Errors, time.GetUtcNowDateTime(), ct);
        if (up is { IsSuccess: true, Value: true })
        {
            logger.ChannelUp(transport.Channel.Name, (nowUtc - down.SinceUtc).TotalSeconds);
        }
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<ItemResult> PublishAsync(OutgoingMessage message, CancellationToken recordCt, CancellationToken ct)
    {
        var tryNumber = message.Delivery.TryCount + 1;
        var hasKeptTries = Volatile.Read(ref _keptTryCount) != 0;
        if (ClaimLimit.IsReached(message.Delivery))
        {
            return await EndByTheClaimLimitAsync(message, tryNumber, hasKeptTries, recordCt);
        }

        if (hasKeptTries && TakeKeptTry(message.Delivery.Id, tryNumber) is { } keptTry)
        {
            var recorded = await RecordAsync(message, keptTry, nextTryAtUtc: null, recordCt);
            if (recorded.Outcome != ItemOutcome.None)
            {
                ForgetKeptTry(message.Delivery.Id);
            }

            return recorded;
        }

        var sendStarted = time.GetTimestamp();
        var startedAtUtc = time.GetUtcNowDateTime();
        if (TryWithNoSend(message, tryNumber, startedAtUtc) is { } noSend)
        {
            return await RecordAsync(message, noSend, nextTryAtUtc: null, recordCt);
        }

        FailureOr<OutgoingMessage> current;
        try
        {
            current = CurrentVersionOf(message);
        }
        catch (Exception exception)
        {
            return await RecordThrownTryAsync(message, tryNumber, startedAtUtc, exception, recordCt);
        }

        if (current.IsFailure)
        {
            var unsupported = TryOf(message, tryNumber, startedAtUtc, startedAtUtc, current.Failure);
            return await RecordAsync(message, unsupported, NextTryAtUtc(message, unsupported), recordCt);
        }

        return await SendAsync(message, current.Value, tryNumber, sendStarted, startedAtUtc, recordCt, ct);
    }

    /// <summary>
    /// Records a final try with <see cref="FailureTypes.TooManyClaims"/> and no send for a message at the claim limit (D514).
    /// After the record, it logs the event 1411, and forgets a kept try of the message. When the record fails 2 times, the
    /// message stays pending, and the next claim records again.
    /// </summary>
    private async ValueTask<ItemResult> EndByTheClaimLimitAsync(
        OutgoingMessage message, int tryNumber, bool hasKeptTries, CancellationToken recordCt)
    {
        var atUtc = time.GetUtcNowDateTime();
        var ended = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = tryNumber,
            StartedAtUtc = atUtc,
            FinishedAtUtc = atUtc,
            Outcome = PublishOutcome.PermanentError,
            ProviderMessageId = null,
            ErrorCode = FailureTypes.TooManyClaims.Code,
            ErrorName = FailureTypes.TooManyClaims.Name,
            ErrorMessage = ClaimLimit.TextOf(message.Delivery),
        };
        var result = await RecordAsync(message, ended, nextTryAtUtc: null, recordCt);
        if (result.Outcome != ItemOutcome.Failed)
        {
            return result;
        }

        var target = TargetLogIds.Of(message.Target);
        logger.OutgoingMessageEndedByTheClaimLimit(
            message.Delivery.Id, message.SourceMessageId, message.Type.Name, message.Channel.Name, message.Tenant?.Value, target.UserId,
            target.CompanyId, message.Flags, message.Delivery.ClaimCount, message.Delivery.TryCount);
        if (hasKeptTries)
        {
            ForgetKeptTry(message.Delivery.Id);
        }

        return result;
    }

    /// <summary>
    /// Gives the kept try of a message when its number is the next try number of the message, so the work records it with
    /// no send. A kept try with another number goes away, because another process recorded a try of the message (D517).
    /// </summary>
    private PublishTry? TakeKeptTry(Guid id, int tryNumber)
    {
        lock (_keptTriesLock)
        {
            if (!_keptTries.TryGetValue(id, out var kept))
            {
                return null;
            }

            if (kept.TryNumber == tryNumber)
            {
                return kept;
            }

            _keptTries.Remove(id);
            Volatile.Write(ref _keptTryCount, _keptTries.Count);
            return null;
        }
    }

    private void ForgetKeptTry(Guid id)
    {
        lock (_keptTriesLock)
        {
            _keptTries.Remove(id);
            Volatile.Write(ref _keptTryCount, _keptTries.Count);
        }
    }

    /// <summary>
    /// Keeps the try of a send that succeeded and that the store did not record, and logs the event 1410, also when the
    /// set is full. A full set keeps no new try, so that message is sent again at its next claim (D517).
    /// </summary>
    private void KeepSentTry(OutgoingMessage message, PublishTry sent, Failure recordError)
    {
        lock (_keptTriesLock)
        {
            if (_keptTries.Count < _maxKeptTries || _keptTries.ContainsKey(sent.OutgoingMessageId))
            {
                _keptTries[sent.OutgoingMessageId] = sent;
                Volatile.Write(ref _keptTryCount, _keptTries.Count);
            }
        }

        var target = TargetLogIds.Of(message.Target);
        logger.SentTryNotRecorded(
            message.Delivery.Id, message.SourceMessageId, message.Type.Name, message.Channel.Name, message.Tenant?.Value, target.UserId,
            target.CompanyId, message.Flags, sent.TryNumber, recordError.Type.Code, recordError.Type.Name, recordError.Message);
    }

    private PublishTry? TryWithNoSend(OutgoingMessage message, int tryNumber, DateTime startedAtUtc) =>
        message.Delivery.ExpiresAtUtc <= startedAtUtc ? NoSendTry(message, tryNumber, startedAtUtc, PublishOutcome.Expired, FailureTypes.Expired)
        : IsTest(message) && testDelivery.Mode == TestDeliveryMode.Suppress
            ? NoSendTry(message, tryNumber, startedAtUtc, PublishOutcome.Suppressed, error: null)
        : null;

    private static PublishTry NoSendTry(OutgoingMessage message, int tryNumber, DateTime atUtc, PublishOutcome outcome, FailureType? error) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = tryNumber,
            StartedAtUtc = atUtc,
            FinishedAtUtc = atUtc,
            Outcome = outcome,
            ProviderMessageId = null,
            ErrorCode = error?.Code,
            ErrorName = error?.Name,
            ErrorMessage = null,
        };

    private FailureOr<OutgoingMessage> CurrentVersionOf(OutgoingMessage message) =>
        upgrades.TryGetValue(message.ContentType, out var upgrade) ? upgrade.Upgrade(message) : message;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<ItemResult> SendAsync(
        OutgoingMessage message, OutgoingMessage current, int tryNumber, long sendStarted, DateTime startedAtUtc,
        CancellationToken recordCt, CancellationToken ct)
    {
        using var lease = _leaseEnds.Rent(message, ct);
        if (lease.HasEnded)
        {
            return await ReleaseNotStartedAsync(message, recordCt);
        }

        using var span = SendSpan.Start(message, tryNumber);
        FailureOr<PublishReceipt> sent;
        try
        {
            sent = await transport.SendAsync(current, RedirectOf(message), lease.TokenOr(ct));
        }
        catch (OperationCanceledException) when (IsTheEndOfTheLease(lease, ct))
        {
            sent = LeaseEndedError(message);
        }
        catch (Exception exception) when (!IsCancellationOf(exception, ct))
        {
            span.Finish(PublishOutcome.TransientError, new Failure(FailureTypes.Exception));
            var thrown = await RecordThrownTryAsync(message, tryNumber, startedAtUtc, exception, recordCt);
            answer.Record();
            return thrown;
        }

        if (sent.IsFailure && IsTheEndOfTheLease(lease, ct))
        {
            sent = LeaseEndedError(message);
        }

        var finishedAtUtc = time.GetUtcNowDateTime();
        answer.Record();
        if (IsCancelledByTheStop(sent, ct))
        {
            return ItemResult.None;
        }

        var publishTry = TryOf(message, tryNumber, startedAtUtc, finishedAtUtc, sent);
        span.Finish(publishTry.Outcome, sent.Failure);
        metrics.RecordSendDuration(transport.Channel, publishTry.Outcome, time.GetElapsedTime(sendStarted));
        var result = await RecordAsync(message, publishTry, NextTryAtUtc(message, publishTry, sent.Failure?.RetryAfter), recordCt);
        await CountErrorsInARowAsync(publishTry, ct);
        return result;
    }

    /// <summary>True when the send ended at the end of the lease of its message, and not at the stop (A-2).</summary>
    private static bool IsTheEndOfTheLease(LeaseEnds.LeaseUse lease, CancellationToken ct) =>
        lease.HasEnded && !ct.IsCancellationRequested;

    private Failure LeaseEndedError(OutgoingMessage message) =>
        new(FailureTypes.Unavailable,
            $"A send must end {options.LeaseSafetyMargin} before the end of the lease of its message. The lease ends at {message.Delivery.LeaseUntilUtc:O}.");

    private static bool IsCancellationOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested;

    /// <summary>
    /// Records a transient try with <see cref="FailureTypes.Exception"/> for a transport or an upgrade function that throws. It
    /// does not change the error count of the down state, because a throw is a fault of the code, not an outage (D137).
    /// </summary>
    private async ValueTask<ItemResult> RecordThrownTryAsync(
        OutgoingMessage message, int tryNumber, DateTime startedAtUtc, Exception exception, CancellationToken recordCt)
    {
        LogException(message, exception);
        var thrown = TryOf(
            message, tryNumber, startedAtUtc, time.GetUtcNowDateTime(), Boundary.FailureOf(exception));
        return await RecordAsync(message, thrown, NextTryAtUtc(message, thrown), recordCt);
    }

    private string? RedirectOf(OutgoingMessage message) =>
        IsTest(message) && testDelivery.Mode == TestDeliveryMode.Redirect ? testDelivery.RedirectTo : null;

    private static bool IsTest(OutgoingMessage message) => message.Flags.HasFlag(MessageFlags.Test);

    private static PublishTry TryOf(
        OutgoingMessage message, int tryNumber, DateTime startedAtUtc, DateTime finishedAtUtc, FailureOr<PublishReceipt> sent)
    {
        if (sent.IsFailure)
        {
            var outcome = sent.Failure.Type.IsTransient ? PublishOutcome.TransientError : PublishOutcome.PermanentError;
            return new PublishTry
            {
                OutgoingMessageId = message.Delivery.Id,
                TryNumber = tryNumber,
                StartedAtUtc = startedAtUtc,
                FinishedAtUtc = finishedAtUtc,
                Outcome = outcome,
                ProviderMessageId = null,
                ErrorCode = sent.Failure.Type.Code,
                ErrorName = sent.Failure.Type.Name,
                ErrorMessage = sent.Failure.Message,
            };
        }

        return new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = tryNumber,
            StartedAtUtc = startedAtUtc,
            FinishedAtUtc = finishedAtUtc,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = sent.Value.ProviderMessageId,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
            ProviderResponse = sent.Value.ProviderResponse,
        };
    }

    private DateTime? NextTryAtUtc(OutgoingMessage message, PublishTry failed, TimeSpan? retryAfter = null) =>
        failed.Outcome == PublishOutcome.TransientError && failed.TryNumber < message.Delivery.MaxTryCount
            ? RetrySchedule.NextTryAtUtc(
                message.Delivery.Id, failed.TryNumber, failed.FinishedAtUtc, retryOptions.Get(message.ContentType), retryAfter)
            : null;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<ItemResult> RecordAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken recordCt)
    {
        // The record token, not ct, on purpose (D383): the stop of the host must not cancel the record of a finished send or pipeline.
        var error = await store.RecordTryAsync(message, publishTry, nextTryAtUtc, recordCt);
        var repeated = error is null ? null : await store.RecordTryAsync(message, publishTry, nextTryAtUtc, recordCt);
        if (error is not null && repeated is not null)
        {
            if (publishTry.Outcome == PublishOutcome.Succeeded)
            {
                KeepSentTry(message, publishTry, repeated);
            }

            return ItemResult.None;
        }

        var outcome = OutcomeOf(publishTry.Outcome, nextTryAtUtc);
        MeasureRecordedTry(message, publishTry, outcome);
        return new ItemResult(outcome, nextTryAtUtc);
    }

    private void MeasureRecordedTry(OutgoingMessage message, PublishTry publishTry, ItemOutcome outcome)
    {
        metrics.RecordTry(message, publishTry.Outcome);
        if (outcome == ItemOutcome.Failed)
        {
            metrics.RecordFailed(message, publishTry.ErrorName);
        }

        if (publishTry.Outcome == PublishOutcome.Succeeded)
        {
            metrics.RecordDeliveryDelay(message, publishTry.FinishedAtUtc - message.Delivery.CreatedAtUtc);
        }
    }

    private async ValueTask CountErrorsInARowAsync(PublishTry publishTry, CancellationToken ct)
    {
        if (publishTry.Outcome is PublishOutcome.Succeeded or PublishOutcome.PermanentError)
        {
            Volatile.Write(ref _errorsInARow, 0);
        }
        else if (publishTry.Outcome == PublishOutcome.TransientError
            && Interlocked.Increment(ref _errorsInARow) >= downOptions.ErrorThreshold)
        {
            await MarkDownAsync(publishTry, ct);
        }
    }

    private async ValueTask MarkDownAsync(PublishTry lastTry, CancellationToken ct)
    {
        var down = new ChannelDown
        {
            Channel = transport.Channel,
            Reason = ChannelDownReason.Errors,
            SinceUtc = lastTry.FinishedAtUtc,
            NextCheckAtUtc = lastTry.FinishedAtUtc + downOptions.CheckInterval,
            ErrorCode = lastTry.ErrorCode,
            ErrorName = lastTry.ErrorName,
            Note = null,
        };
        var wrote = await channelStates.SetChannelDownAsync(down, ct);
        if (wrote.IsFailure)
        {
            return;
        }

        _down = down;
        if (wrote.Value)
        {
            logger.ChannelDown(transport.Channel.Name, lastTry.ErrorCode, lastTry.ErrorName);
        }
    }

    private static bool IsCancelledByTheStop(FailureOr<PublishReceipt> sent, CancellationToken ct) =>
        sent.IsFailure && sent.Failure.Type == FailureTypes.OperationCancelled && ct.IsCancellationRequested;

    private static ItemOutcome OutcomeOf(PublishOutcome outcome, DateTime? nextTryAtUtc) => outcome switch
    {
        PublishOutcome.Succeeded or PublishOutcome.Suppressed => ItemOutcome.Succeeded,
        PublishOutcome.TransientError when nextTryAtUtc is not null => ItemOutcome.Retried,
        _ => ItemOutcome.Failed,
    };
}
