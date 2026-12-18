using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The logging wrapper of the delivery commands of one key (section 4.15, D289). It logs each change at the Information level
/// with the action, the channel, the filters of the query, the meaningless ids of the call (D37), and the counts
/// (section 4.19), with the event ids of the delivery management. It never logs an event, an envelope, an address, or a note.
/// </summary>
internal sealed class DeliveryCommandsLoggingWrapper(
    IDeliveryCommands inner, TenantKey key, ILogger<DeliveryCommandsLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), IDeliveryCommands
{
    public static IDeliveryCommands Wrap(IServiceProvider tenantServices, TenantKey key, IDeliveryCommands inner) =>
        new DeliveryCommandsLoggingWrapper(
            inner, key, Loggers.For<DeliveryCommandsLoggingWrapper>(tenantServices), tenantServices.GetRequiredService<TimeProvider>());

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> PauseChannelAsync(ChannelId channel, string? note, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.PauseChannelAsync(channel, note, ct);
        LogChannelChange(nameof(PauseChannelAsync), channel, error, started);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> ResumeChannelAsync(ChannelId channel, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.ResumeChannelAsync(channel, ct);
        LogChannelChange(nameof(ResumeChannelAsync), channel, error, started);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeliveryActionResult>> RetryReceivedAsync(InboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.RetryReceivedAsync(query, ct);
        LogMessagesChange(nameof(RetryReceivedAsync), query, result, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeliveryActionResult>> CancelReceivedAsync(InboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CancelReceivedAsync(query, ct);
        LogMessagesChange(nameof(CancelReceivedAsync), query, result, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeliveryActionResult>> RetryOutgoingAsync(OutboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.RetryOutgoingAsync(query, ct);
        LogMessagesChange(nameof(RetryOutgoingAsync), query, result, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeliveryActionResult>> CancelOutgoingAsync(OutboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CancelOutgoingAsync(query, ct);
        LogMessagesChange(nameof(CancelOutgoingAsync), query, result, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeletedMessages>> DeleteTestDataAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.DeleteTestDataAsync(ct);
        LogDelete(nameof(DeleteTestDataAsync), result, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DeletedMessages>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PurgeAsync(finishedBeforeUtc, maxCount, ct);
        LogDelete(nameof(PurgeAsync), result, started);
        return result;
    }

    private void LogChannelChange(string operation, ChannelId channel, Failure? error, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.ChannelChanged(operation, channel.Name, elapsedMs);
        }
        else
        {
            LogFailure(operation, new MessageLogIds(Channel: channel.Name), error, elapsedMs);
        }
    }

    private void LogMessagesChange(string operation, InboxQuery query, FailureOr<DeliveryActionResult> result, long started) =>
        LogMessagesChange(operation, MessageLogIds.Of(query), result, started, WritesTheChange(result) ? FiltersOf(query) : null);

    private void LogMessagesChange(string operation, OutboxQuery query, FailureOr<DeliveryActionResult> result, long started) =>
        LogMessagesChange(operation, MessageLogIds.Of(query), result, started, WritesTheChange(result) ? FiltersOf(query) : null);

    private bool WritesTheChange(FailureOr<DeliveryActionResult> result) => !result.IsFailure && logger.IsEnabled(LogLevel.Information);

    private void LogMessagesChange(
        string operation, MessageLogIds ids, FailureOr<DeliveryActionResult> result, long started, string? filters)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            LogFailure(operation, ids, result.Failure!, elapsedMs);
        }
        else if (filters is not null)
        {
            logger.MessagesChanged(
                operation, key.Tenant?.Value, filters, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
                ids.CompanyId, result.Value.Matched, result.Value.Changed, elapsedMs);
        }
    }

    private void LogDelete(string operation, FailureOr<DeletedMessages> result, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            LogFailure(operation, default, result.Failure!, elapsedMs);
        }
        else
        {
            logger.MessagesDeleted(
                operation, result.Value.InboxMessages, result.Value.OutboxMessages, result.Value.AttachmentDays, result.Value.StaticVersions, elapsedMs);
        }
    }

    private void LogFailure(string operation, MessageLogIds ids, Failure error, double elapsedMs)
    {
        var level = FailureLogLevels.For(error);
        logger.OperationFailed(
            level, operation, key.Tenant?.Value, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
            ids.CompanyId, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
    }

    private static string FiltersOf(InboxQuery query) =>
        Describe(query.Ids, query.Status, query.Type, channel: null, target: null, sourceMessageId: null, query.CreatedFromUtc,
            query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest);

    private static string FiltersOf(OutboxQuery query) =>
        Describe(query.Ids, query.Status, query.Type, query.Channel, query.Target, query.SourceMessageId, query.CreatedFromUtc,
            query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest);

    /// <summary>
    /// Describes the given filters. A target gives only its kind, because the event holds the id of a user target or a company
    /// target as its own property.
    /// </summary>
    private static string Describe(
        IReadOnlyList<Guid>? ids, DeliveryStatus? status, MessageType? type, ChannelId? channel, DeliveryTarget? target,
        Guid? sourceMessageId, DateTime? createdFromUtc, DateTime? createdToUtc, DateTime? dueBeforeUtc, bool includeTest) =>
        string.Join(", ", new[]
        {
            ids is null ? null : $"ids: {ids.Count}",
            status is null ? null : $"status: {status}",
            type is null ? null : $"type: {type.Value.Name}",
            channel is null ? null : $"channel: {channel.Value.Name}",
            target is null ? null : $"target: {target.Value.Kind}",
            sourceMessageId is null ? null : $"source: {sourceMessageId:D}",
            createdFromUtc is null ? null : $"created from: {createdFromUtc.Value.ToString("O", CultureInfo.InvariantCulture)}",
            createdToUtc is null ? null : $"created to: {createdToUtc.Value.ToString("O", CultureInfo.InvariantCulture)}",
            dueBeforeUtc is null ? null : $"due before: {dueBeforeUtc.Value.ToString("O", CultureInfo.InvariantCulture)}",
            includeTest ? "include test" : null,
        }.OfType<string>());
}
