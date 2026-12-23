using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process delivery queries and commands of one tenant key (section 4.19, D289): the message members use the tenant
/// stores of the key, the channel members use the channel state role of all tenants, and the test data delete and the purge
/// use the housekeeping roles of all tenants (D551). The purge also purges the attachment store, when the host has one (D608).
/// The inbox store is optional. The content and the route trace are JSON text of the content type registry (D290).
/// </summary>
// ponytail: a bulk action runs inside the call, a background job if a UI needs very large actions
internal sealed class DeliveryManager(
    TenantKey key,
    IOutboxStore outbox,
    IInboxStore? inbox,
    IChannelStateStore channelStates,
    IOutboxHousekeepingStore outboxHousekeeping,
    IInboxHousekeepingStore? inboxHousekeeping,
    IMessageRegistry registry,
    IDispatchSignal signal,
    IOptionsMonitor<RetryOptions> retryOptions,
    MsgHatchJson json,
    TimeProvider time,
    ILogger logger,
    IAttachmentStore? attachments) : IDeliveryQueries, IDeliveryCommands
{
    private const int _bulkPageLimit = 500;

    /// <summary>The time that each attachment file stays: the longest expiry that the retry options allow, and 1 day (D623).</summary>
    private static readonly TimeSpan _attachmentRetention =
        TimeSpan.Parse(RetryOptions.LongestExpiry, CultureInfo.InvariantCulture) + TimeSpan.FromDays(1);

    public static DeliveryManager Create(IServiceProvider tenantServices, TenantKey key) =>
        new(
            key,
            tenantServices.GetRequiredService<IOutboxStore>(),
            tenantServices.GetService<IInboxStore>(),
            tenantServices.GetRequiredService<IChannelStateStore>(),
            tenantServices.GetRequiredService<IOutboxHousekeepingStore>(),
            tenantServices.GetService<IInboxHousekeepingStore>(),
            tenantServices.GetRequiredService<IMessageRegistry>(),
            tenantServices.GetRequiredService<IDispatchSignal>(),
            tenantServices.GetRequiredService<IOptionsMonitor<RetryOptions>>(),
            tenantServices.GetRequiredService<MsgHatchJson>(),
            tenantServices.GetRequiredService<TimeProvider>(),
            Loggers.For<DeliveryCommandsLoggingWrapper>(tenantServices),
            tenantServices.GetService<IAttachmentStore>());

    public async ValueTask<FailureOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct)
    {
        var downs = await channelStates.GetDownChannelsAsync(ct);
        if (downs.IsFailure)
        {
            return downs.Failure!;
        }

        var counts = await channelStates.CountAsync(new TrafficQuery { Status = DeliveryStatus.Pending, IncludeTest = true }, ct);
        return counts.IsFailure
            ? counts.Failure!
            : FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([.. registry.Channels.Select(descriptor => StatusOf(descriptor, downs.Value, counts.Value))]);
    }

    public async ValueTask<Failure?> PauseChannelAsync(ChannelId channel, string? note, CancellationToken ct)
    {
        if ((DeliveryRules.CheckPause(key, note) ?? UnknownChannelError(channel)) is { } error)
        {
            return error;
        }

        var pause = new ChannelDown
        {
            Channel = channel,
            Reason = ChannelDownReason.Operator,
            SinceUtc = time.GetUtcNowDateTime(),
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = note,
        };
        return (await channelStates.SetChannelDownAsync(pause, ct)).Failure;
    }

    public async ValueTask<Failure?> ResumeChannelAsync(ChannelId channel, CancellationToken ct)
    {
        if ((DeliveryRules.CheckGlobalAction(key) ?? UnknownChannelError(channel)) is { } error)
        {
            return error;
        }

        var resumed = await channelStates.SetChannelUpAsync(channel, reason: null, time.GetUtcNowDateTime(), ct);
        if (resumed.IsFailure)
        {
            return resumed.Failure;
        }

        await NotifyAfterTheChangeAsync(nameof(ResumeChannelAsync), DispatchTopic.ForChannel(channel), ct);
        return null;
    }

    public async ValueTask<FailureOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct)
    {
        if (DeliveryRules.Check(query) is { } error)
        {
            return error;
        }

        var inboxCounts = inbox is null ? FailureOr<IReadOnlyList<MessageCount>>.ForValue([]) : await inbox.CountAsync(query, ct);
        if (inboxCounts.IsFailure)
        {
            return inboxCounts.Failure!;
        }

        var outboxCounts = await outbox.CountAsync(query, ct);
        return outboxCounts.IsFailure ? outboxCounts.Failure! : new TrafficReport(inboxCounts.Value, outboxCounts.Value);
    }

    public async ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct)
    {
        return DeliveryRules.Check(query) is { } error ? error
            : inbox is null ? new MessagePage<ReceivedMessageSummary>([], Next: null)
            : await inbox.QueryAsync(query, ct);
    }

    public async ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct)
    {
        return DeliveryRules.Check(query) is { } error ? error : await outbox.QueryAsync(query, ct);
    }

    public async ValueTask<FailureOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct)
    {
        var history = await outbox.GetAsync(id, ct);
        if (history.IsFailure)
        {
            return history.Failure!;
        }

        if (history.Value is not { } found)
        {
            return NotFound(id);
        }

        var trace = TraceTextOf(found.Message.Trace);
        return trace.IsFailure ? trace.Failure! : new OutgoingMessageDetail(OutgoingMessageSummary.Of(found.Message), trace.Value, found.Tries);
    }

    public async ValueTask<FailureOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct)
    {
        if (inbox is null)
        {
            return NotFound(id);
        }

        var message = await inbox.GetAsync(id, ct);
        return message.IsFailure ? message.Failure! : message.Value is { } found ? ContentOf(id, json.Serialize(found)) : NotFound(id);
    }

    public async ValueTask<FailureOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct)
    {
        var history = await outbox.GetAsync(id, ct);
        return history.IsFailure ? history.Failure! : history.Value is { } found ? ContentOf(id, json.Serialize(found.Message)) : NotFound(id);
    }

    public async ValueTask<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, CancellationToken ct)
    {
        if (DeliveryRules.CheckAttachmentPosition(position) is { } error)
        {
            return error;
        }

        var history = await outbox.GetAsync(id, ct);
        if (history.IsFailure)
        {
            return history.Failure!;
        }

        if (history.Value is not { } found)
        {
            return NotFound(id);
        }

        if (found.Message.Content is not IAttachmentEnvelope { Attachments: { } files } || position >= files.Count)
        {
            return new Failure(FailureTypes.NotFound, $"The outgoing message {id} has no attachment at the position {position}.");
        }

        if (attachments is null)
        {
            return new Failure(
                FailureTypes.Unavailable,
                "The outgoing message has attachments, so the host needs an attachment store to read them. Call UseFileAttachmentStore with the root of the composing host.");
        }

        var file = files[position];
        var stream = await attachments.OpenReadAsync(file.Key, ct);
        return stream.IsFailure ? stream.Failure! : new OutgoingAttachment(file.FileName, file.ContentType, stream.Value);
    }

    public async ValueTask<FailureOr<DeliveryActionResult>> RetryReceivedAsync(InboxQuery query, CancellationToken ct)
    {
        if (DeliveryRules.CheckBulkAction(query) is { } error)
        {
            return error;
        }

        if (inbox is null)
        {
            return new DeliveryActionResult(0, 0);
        }

        var addedTries = retryOptions.Get(OptionNames.Inbox).MaxTryCount;
        var changedAMessage = false;
        var result = await RunOnPagesAsync(
            after => inbox.QueryAsync(query with { Limit = _bulkPageLimit, After = after }, ct),
            async page =>
            {
                var retried = await inbox.RetryAsync(IdsOf(page), time.GetUtcNowDateTime(), addedTries, ct);
                changedAMessage |= retried is { IsSuccess: true, Value: > 0 };
                return retried;
            });
        if (changedAMessage)
        {
            await NotifyAfterTheChangeAsync(nameof(RetryReceivedAsync), DispatchTopic.Inbox, ct);
        }

        return result;
    }

    public async ValueTask<FailureOr<DeliveryActionResult>> CancelReceivedAsync(InboxQuery query, CancellationToken ct)
    {
        return DeliveryRules.CheckBulkAction(query) is { } error ? error
            : inbox is null ? new DeliveryActionResult(0, 0)
            : await RunOnPagesAsync(
                after => inbox.QueryAsync(query with { Limit = _bulkPageLimit, After = after }, ct),
                async page => await inbox.CancelAsync(IdsOf(page), time.GetUtcNowDateTime(), ct));
    }

    public async ValueTask<FailureOr<DeliveryActionResult>> RetryOutgoingAsync(OutboxQuery query, CancellationToken ct)
    {
        if (DeliveryRules.CheckBulkAction(query) is { } error)
        {
            return error;
        }

        HashSet<ChannelId> changedChannels = [];
        var result = await RunOnPagesAsync(
            after => outbox.QueryAsync(query with { Limit = _bulkPageLimit, After = after }, ct),
            page => RetryEachContentTypeAsync(page, changedChannels, ct));
        foreach (var channel in changedChannels)
        {
            await NotifyAfterTheChangeAsync(nameof(RetryOutgoingAsync), DispatchTopic.ForChannel(channel), ct);
        }

        return result;
    }

    public async ValueTask<FailureOr<DeliveryActionResult>> CancelOutgoingAsync(OutboxQuery query, CancellationToken ct)
    {
        return DeliveryRules.CheckBulkAction(query) is { } error ? error
            : await RunOnPagesAsync(
                after => outbox.QueryAsync(query with { Limit = _bulkPageLimit, After = after }, ct),
                async page => await outbox.CancelAsync(IdsOf(page), time.GetUtcNowDateTime(), ct));
    }

    public async ValueTask<FailureOr<DeletedMessages>> DeleteTestDataAsync(CancellationToken ct)
    {
        if (DeliveryRules.CheckGlobalAction(key) is { } error)
        {
            return error;
        }

        var inboxDeleted = inboxHousekeeping is null ? 0 : await inboxHousekeeping.DeleteTestDataAsync(ct);
        if (inboxDeleted.IsFailure)
        {
            return inboxDeleted.Failure!;
        }

        var outboxDeleted = await outboxHousekeeping.DeleteTestDataAsync(ct);
        return outboxDeleted.IsFailure ? outboxDeleted.Failure! : new DeletedMessages(inboxDeleted.Value, outboxDeleted.Value);
    }

    public async ValueTask<FailureOr<DeletedMessages>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        if ((DeliveryRules.CheckPurge(key, finishedBeforeUtc, maxCount) ?? FinishTimeError(finishedBeforeUtc)) is { } error)
        {
            return error;
        }

        var inboxPurged = inboxHousekeeping is null ? 0 : await inboxHousekeeping.PurgeAsync(finishedBeforeUtc, maxCount, ct);
        if (inboxPurged.IsFailure)
        {
            return inboxPurged.Failure!;
        }

        var outboxPurged = await outboxHousekeeping.PurgeAsync(finishedBeforeUtc, maxCount, ct);
        if (outboxPurged.IsFailure)
        {
            return outboxPurged.Failure!;
        }

        var files = attachments is null ? new DeletedAttachments() : await attachments.PurgeAsync(AttachmentCutoffOf(finishedBeforeUtc), ct);
        return files.IsFailure
            ? files.Failure!
            : new DeletedMessages(inboxPurged.Value, outboxPurged.Value, files.Value.Days, files.Value.StaticVersions);
    }

    /// <summary>
    /// The cutoff of the attachment files (D608, D623): the earlier of the cutoff of the messages and the time minus 31 days.
    /// It reads no registration, because a waiting email keeps the expiry of its compose, also when the registration changes.
    /// So a deleted day holds no file of an email that can still go out.
    /// </summary>
    private DateTime AttachmentCutoffOf(DateTime finishedBeforeUtc)
    {
        var floor = time.GetUtcNowDateTime() - _attachmentRetention;
        return finishedBeforeUtc < floor ? finishedBeforeUtc : floor;
    }

    /// <summary>
    /// Runs an action on each page of a query, from the first page to the page with no next cursor, and sums the matched
    /// and the changed messages. The cursor stays correct while the action changes the messages (D112).
    /// </summary>
    private static async Task<FailureOr<DeliveryActionResult>> RunOnPagesAsync<T>(
        Func<MessageCursor?, ValueTask<FailureOr<MessagePage<T>>>> query, Func<MessagePage<T>, Task<FailureOr<int>>> action)
    {
        var (matched, changed) = (0, 0);
        MessageCursor? after = null;
        do
        {
            var page = await query(after);
            if (page.IsFailure)
            {
                return page.Failure!;
            }

            var ids = await action(page.Value);
            if (ids.IsFailure)
            {
                return ids.Failure!;
            }

            matched += page.Value.Items.Count;
            changed += ids.Value;
            after = page.Value.Next;
        }
        while (after is not null);

        return new DeliveryActionResult(matched, changed);
    }

    /// <summary>Retries the messages of a page with one store call for each content type, with the retry options of that content type (D87).</summary>
    private async Task<FailureOr<int>> RetryEachContentTypeAsync(
        MessagePage<OutgoingMessageSummary> page, HashSet<ChannelId> changedChannels, CancellationToken ct)
    {
        var changed = 0;
        foreach (var group in page.Items.GroupBy(static summary => summary.ContentType, StringComparer.Ordinal))
        {
            var retried = await outbox.RetryAsync(
                [.. group.Select(static summary => summary.Delivery.Id)], time.GetUtcNowDateTime(), retryOptions.Get(group.Key).MaxTryCount, ct);
            if (retried.IsFailure)
            {
                return retried.Failure!;
            }

            if (retried.Value > 0)
            {
                changedChannels.UnionWith(group.Select(static summary => summary.Channel));
            }

            changed += retried.Value;
        }

        return changed;
    }

    /// <summary>
    /// Notifies the loops of a topic after a change. A failed notification does not fail the change, which the store
    /// already holds: it gives the event 1805, and a loop claims the messages at its next poll (D469).
    /// </summary>
    private async Task NotifyAfterTheChangeAsync(string operation, DispatchTopic topic, CancellationToken ct)
    {
        if (await signal.NotifySafelyAsync(topic, ct) is { } error)
        {
            logger.ChangeNotifyFailed(operation, key.Tenant?.Value, topic.Name, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    private static ChannelStatus StatusOf(ChannelDescriptor descriptor, IReadOnlyList<ChannelDown> downs, IReadOnlyList<MessageCount> counts)
    {
        MessageCount[] pending = [.. counts.Where(count => count.Channel == descriptor.Id)];
        return new ChannelStatus
        {
            Descriptor = descriptor,
            Down = downs.FirstOrDefault(down => down.Channel == descriptor.Id),
            Pending = pending.Where(static count => !count.Test).Sum(static count => count.Count),
            PendingTest = pending.Where(static count => count.Test).Sum(static count => count.Count),
            OldestDueAtUtc = pending.Min(static count => count.OldestDueAtUtc),
        };
    }

    private FailureOr<string?> TraceTextOf(RouteTrace? trace) =>
        trace is null ? FailureOr<string?>.ForValue(null) : json.SerializeTrace(trace).ThenIfSuccess(static text => FailureOr<string?>.ForValue(text));

    private static FailureOr<MessageContent> ContentOf(Guid id, FailureOr<byte[]> utf8Json) =>
        utf8Json.IsFailure ? utf8Json.Failure : new MessageContent(id, Encoding.UTF8.GetString(utf8Json.Value));

    private static Guid[] IdsOf(MessagePage<ReceivedMessageSummary> page) => [.. page.Items.Select(static summary => summary.Delivery.Id)];

    private static Guid[] IdsOf(MessagePage<OutgoingMessageSummary> page) => [.. page.Items.Select(static summary => summary.Delivery.Id)];

    private Failure? UnknownChannelError(ChannelId channel) =>
        registry.FindChannel(channel) is null ? new Failure(FailureTypes.NotFound, $"The channel {channel.Name} is not registered.") : null;

    private Failure? FinishTimeError(DateTime finishedBeforeUtc) =>
        time.GetUtcNowDateTime() is var nowUtc && finishedBeforeUtc > nowUtc
            ? new Failure(
                FailureTypes.ValidationFailed,
                $"finishedBeforeUtc must be the current time or earlier. It is {finishedBeforeUtc:O}, and the current time is {nowUtc:O}.")
            : null;

    private static Failure NotFound(Guid id) => new(FailureTypes.NotFound, $"The message {id:D} is not stored for this tenant.");
}
