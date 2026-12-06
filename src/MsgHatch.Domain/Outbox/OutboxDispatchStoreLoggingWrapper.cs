using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Outbox;

/// <summary>The logging wrapper of the outbox dispatch store (section 4.15). It never logs the note of a person.</summary>
internal sealed class OutboxDispatchStoreLoggingWrapper(
    IOutboxDispatchStore inner, ILogger<OutboxDispatchStoreLoggingWrapper> logger, TimeProvider time) : IOutboxDispatchStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.ClaimDueAsync(channel, maxCount, nowUtc, lease, ct);
        LogClaim(channel, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Error?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.RecordTryAsync(message, publishTry, nextTryAtUtc, ct);
        LogRecordTry(message, publishTry, error, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.ReleaseAsync(messages, nowUtc, ct);
        LogManagement(nameof(ReleaseAsync), result.Error, result.IsError ? 0 : result.Value, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<int>> DeleteTestDataAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.DeleteTestDataAsync(ct);
        LogDeleteTestData(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CountAsync(query, ct);
        LogManagement(nameof(CountAsync), result.Error, result.IsError ? 0 : result.Value.Count, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PurgeAsync(finishedBeforeUtc, maxCount, ct);
        LogManagement(nameof(PurgeAsync), result.Error, result.IsError ? 0 : result.Value, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetDownChannelsAsync(ct);
        LogGetDownChannels(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SetChannelDownAsync(down, ct);
        LogChange(nameof(SetChannelDownAsync), down.Channel, down.Reason, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SetChannelUpAsync(channel, reason, upAtUtc, ct);
        LogChange(nameof(SetChannelUpAsync), channel, reason, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetChannelStatesAsync(fromUtc, ct);
        LogGetChannelStates(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<ErrorOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.TryStartChannelCheckAsync(channel, nowUtc, nextCheckAtUtc, ct);
        LogChange(nameof(TryStartChannelCheckAsync), channel, ChannelDownReason.Errors, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Error?> CheckHealthAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.CheckHealthAsync(ct);
        LogManagement(nameof(CheckHealthAsync), error, 0, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    private void LogClaim(ChannelId channel, ErrorOr<ClaimResult<OutgoingMessage>> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.ClaimFailed(
                level, channel.Name, elapsedMs, result.Error.Type.Code, result.Error.Type.Name, result.Error.Message, result.Error.Exception);
        }
        else
        {
            var (count, down) = (result.Value.Messages.Count, result.Value.Down?.Reason);
            logger.ClaimSucceeded(count, channel.Name, down, elapsedMs);
        }
    }

    private void LogRecordTry(OutgoingMessage message, PublishTry publishTry, Error? error, double elapsedMs)
    {
        var target = TargetLogIds.Of(message.Target);
        if (error is null)
        {
            logger.RecordTrySucceeded(
                publishTry.TryNumber, publishTry.Outcome, message.Delivery.Id, message.SourceMessageId, message.Type.Name,
                message.Channel.Name, message.Tenant?.Value, target.UserId, target.CompanyId,
                message.Flags, elapsedMs);
        }
        else
        {
            var level = ErrorLogLevels.For(error);
            logger.RecordTryFailed(
                level, publishTry.TryNumber, publishTry.Outcome, message.Delivery.Id, message.SourceMessageId, message.Type.Name,
                message.Channel.Name, message.Tenant?.Value, target.UserId, target.CompanyId,
                message.Flags, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    private void LogDeleteTestData(ErrorOr<int> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.DeleteTestDataFailed(
                level, elapsedMs, result.Error.Type.Code, result.Error.Type.Name,
                result.Error.Message, result.Error.Exception);
        }
        else
        {
            logger.DeleteTestDataSucceeded(result.Value, elapsedMs);
        }
    }

    private void LogManagement(string operation, Error? error, int count, double elapsedMs)
    {
        if (error is null)
        {
            logger.ManagementSucceeded(operation, count, elapsedMs);
        }
        else
        {
            var level = ErrorLogLevels.For(error);
            logger.ManagementFailed(level, operation, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    private void LogGetDownChannels(ErrorOr<IReadOnlyList<ChannelDown>> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.GetDownChannelsFailed(
                level, elapsedMs, result.Error.Type.Code, result.Error.Type.Name, result.Error.Message, result.Error.Exception);
        }
        else
        {
            logger.GetDownChannelsSucceeded(result.Value.Count, elapsedMs);
        }
    }

    private void LogGetChannelStates(ErrorOr<IReadOnlyList<ChannelState>> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.GetChannelStatesFailed(
                level, elapsedMs, result.Error.Type.Code, result.Error.Type.Name, result.Error.Message, result.Error.Exception);
        }
        else
        {
            logger.GetChannelStatesSucceeded(result.Value.Count, elapsedMs);
        }
    }

    private void LogChange(string operation, ChannelId channel, ChannelDownReason? reason, ErrorOr<bool> result, double elapsedMs)
    {
        if (result.IsError)
        {
            var level = ErrorLogLevels.For(result.Error);
            logger.ChannelStateChangeFailed(
                level, operation, channel.Name, reason, elapsedMs, result.Error.Type.Code, result.Error.Type.Name,
                result.Error.Message, result.Error.Exception);
        }
        else
        {
            logger.ChannelStateChangeSucceeded(operation, channel.Name, reason, result.Value, elapsedMs);
        }
    }
}
