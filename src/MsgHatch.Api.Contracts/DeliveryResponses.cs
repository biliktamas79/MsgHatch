using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>The state of one registered channel in the body of <c>GET {prefix}/channels</c> (section 4.19, D164, D291).</summary>
public sealed record ChannelStatusResponse
{
    /// <summary>The id of the channel, for example <c>Email</c>.</summary>
    public required string Id { get; init; }

    /// <summary>The display name.</summary>
    public required string Name { get; init; }

    /// <summary>The features, as one text (D155).</summary>
    public required ChannelFeatures Features { get; init; }

    /// <summary>The optional description.</summary>
    public required string? Description { get; init; }

    /// <summary>False when the pipeline skips each route on the channel (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>The down state, or null when the channel is up.</summary>
    public required ChannelDownResponse? Down { get; init; }

    /// <summary>The number of pending real messages in all tenants.</summary>
    public required int Pending { get; init; }

    /// <summary>The number of pending test messages in all tenants.</summary>
    public required int PendingTest { get; init; }

    /// <summary>The earliest next try time of all pending messages, or null.</summary>
    public required DateTime? OldestDueAtUtc { get; init; }

    /// <summary>Gives the body of the state of a channel (D228).</summary>
    /// <param name="status">The state.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The state is null.</exception>
    public static ChannelStatusResponse From(ChannelStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return new ChannelStatusResponse
        {
            Id = status.Descriptor.Id.Name,
            Name = status.Descriptor.Name,
            Features = status.Descriptor.Features,
            Description = status.Descriptor.Description,
            Enabled = status.Descriptor.Enabled,
            Down = status.Down is { } down ? ChannelDownResponse.From(down) : null,
            Pending = status.Pending,
            PendingTest = status.PendingTest,
            OldestDueAtUtc = status.OldestDueAtUtc,
        };
    }

    /// <summary>
    /// Gives the state of the body. The body has no settings type, so the descriptor has the settings type
    /// <see cref="ChannelSettings"/>. An id that is not valid, or no name, gives <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The state, or an error.</returns>
    public FailureOr<ChannelStatus> ToStatus()
    {
        var id = WireValues.ChannelOf(Id);
        return id.IsFailure ? id.Failure
            : Name is null ? WireValues.Invalid($"The channel {Id} of the response must have a name, not null.")
            : new ChannelStatus
            {
                Descriptor = new ChannelDescriptor<ChannelSettings>(id.Value, Name, Features, Description, Enabled),
                Down = Down?.ToDown(id.Value),
                Pending = Pending,
                PendingTest = PendingTest,
                OldestDueAtUtc = OldestDueAtUtc,
            };
    }
}

/// <summary>One count row of <c>GET {prefix}/traffic</c> (D164, D291).</summary>
public sealed record MessageCountResponse
{
    /// <summary>The message type.</summary>
    public required string Type { get; init; }

    /// <summary>The channel, or null for the inbox.</summary>
    public required string? Channel { get; init; }

    /// <summary>The status. A status that the client does not know has the value -1 (D549).</summary>
    public required DeliveryStatus Status { get; init; }

    /// <summary>True for the test messages.</summary>
    public required bool Test { get; init; }

    /// <summary>The number of messages.</summary>
    public required int Count { get; init; }

    /// <summary>The earliest next try time, only for the status <c>Pending</c>.</summary>
    public required DateTime? OldestDueAtUtc { get; init; }

    /// <summary>Gives the body of a count (D228).</summary>
    /// <param name="count">The count.</param>
    /// <returns>The body.</returns>
    public static MessageCountResponse From(MessageCount count) =>
        new()
        {
            Type = count.Type.Name,
            Channel = count.Channel?.Name,
            Status = count.Status,
            Test = count.Test,
            Count = count.Count,
            OldestDueAtUtc = count.OldestDueAtUtc,
        };

    /// <summary>
    /// Gives the count of the body. A name that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228). A
    /// status that the client does not know stays -1 (D549).
    /// </summary>
    /// <returns>The count, or an error.</returns>
    public FailureOr<MessageCount> ToCount()
    {
        var type = WireValues.MessageTypeOf(Type);
        var channel = Channel is null ? FailureOr<ChannelId?>.ForValue(null) : WireValues.ChannelOf(Channel).ThenIfSuccess(static id => FailureOr<ChannelId?>.ForValue(id));
        return (type.Failure ?? channel.Failure) is { } invalid
            ? invalid
            : new MessageCount
            {
                Type = type.Value,
                Channel = channel.Value,
                Status = Status,
                Test = Test,
                Count = Count,
                OldestDueAtUtc = OldestDueAtUtc,
            };
    }
}

/// <summary>The body of <c>GET {prefix}/traffic</c> (D291).</summary>
[Equatable]
public sealed partial record TrafficReportResponse
{
    /// <summary>The counts of the received messages.</summary>
    [SequenceEquality]
    public required IReadOnlyList<MessageCountResponse> Inbox { get; init; }

    /// <summary>The counts of the outgoing messages.</summary>
    [SequenceEquality]
    public required IReadOnlyList<MessageCountResponse> Outbox { get; init; }

    /// <summary>Gives the body of a traffic report (D228).</summary>
    /// <param name="report">The report.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The report is null.</exception>
    public static TrafficReportResponse From(TrafficReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new TrafficReportResponse
        {
            Inbox = [.. report.Inbox.Select(MessageCountResponse.From)],
            Outbox = [.. report.Outbox.Select(MessageCountResponse.From)],
        };
    }

    /// <summary>
    /// Gives the report of the body. No list, a null row, or a row that is not valid gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The report, or an error.</returns>
    public FailureOr<TrafficReport> ToReport()
    {
        var inbox = CountsOf(Inbox);
        var outbox = CountsOf(Outbox);
        return (inbox.Failure ?? outbox.Failure) is { } invalid ? invalid : new TrafficReport(inbox.Value, outbox.Value);
    }

    private static FailureOr<IReadOnlyList<MessageCount>> CountsOf(IReadOnlyList<MessageCountResponse>? rows)
    {
        if (rows is null)
        {
            return WireValues.Invalid("A traffic report must have the counts of the inbox and of the outbox, not null.");
        }

        var counts = new MessageCount[rows.Count];
        for (var index = 0; index < counts.Length; index++)
        {
            var count = rows[index]?.ToCount() ?? WireValues.Invalid($"A traffic report must have no null count. The count at the index {index} is null.");
            if (count.IsFailure)
            {
                return count.Failure;
            }

            counts[index] = count.Value;
        }

        return counts;
    }
}

/// <summary>A received message with no content, in a page of <c>GET {prefix}/inbox</c> (D291).</summary>
public sealed record ReceivedMessageSummaryResponse
{
    /// <summary>The delivery state.</summary>
    public required DeliveryStateBody Delivery { get; init; }

    /// <summary>The tenant, or null.</summary>
    public required string? Tenant { get; init; }

    /// <summary>The message type.</summary>
    public required string Type { get; init; }

    /// <summary>The contract version of the domain event.</summary>
    public required int ContentVersion { get; init; }

    /// <summary>The flags, as one text. A flag that the client does not know is left out (D549).</summary>
    public required MessageFlags Flags { get; init; }

    /// <summary>Gives the body of a summary (D228).</summary>
    /// <param name="summary">The summary.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The summary is null.</exception>
    public static ReceivedMessageSummaryResponse From(ReceivedMessageSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return new ReceivedMessageSummaryResponse
        {
            Delivery = DeliveryStateBody.From(summary.Delivery),
            Tenant = summary.Tenant?.Value,
            Type = summary.Type.Name,
            ContentVersion = summary.ContentVersion,
            Flags = summary.Flags,
        };
    }

    /// <summary>
    /// Gives the summary of the body. No delivery state, or a tenant or a name that is not valid, gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The summary, or an error.</returns>
    public FailureOr<ReceivedMessageSummary> ToSummary()
    {
        var tenant = WireValues.TenantOf(Tenant);
        var type = WireValues.MessageTypeOf(Type);
        return (tenant.Failure ?? type.Failure) is { } invalid ? invalid
            : Delivery is null ? WireValues.Invalid("A received message of the response must have a delivery state, not null.")
            : new ReceivedMessageSummary
            {
                Delivery = Delivery.ToState(),
                Tenant = tenant.Value,
                Type = type.Value,
                ContentVersion = ContentVersion,
                Flags = Flags,
            };
    }
}

/// <summary>An outgoing message with no content, in a page of <c>GET {prefix}/outbox</c> (D291).</summary>
public sealed record OutgoingMessageSummaryResponse
{
    /// <summary>The delivery state.</summary>
    public required DeliveryStateBody Delivery { get; init; }

    /// <summary>The id of the event that gave the message.</summary>
    public required Guid SourceMessageId { get; init; }

    /// <summary>The tenant, or null.</summary>
    public required string? Tenant { get; init; }

    /// <summary>The message type of the event.</summary>
    public required string Type { get; init; }

    /// <summary>The channel.</summary>
    public required string Channel { get; init; }

    /// <summary>The delivery target.</summary>
    public required DeliveryTargetBody Target { get; init; }

    /// <summary>The content type of the channel envelope.</summary>
    public required string ContentType { get; init; }

    /// <summary>The contract version of the channel envelope.</summary>
    public required int ContentVersion { get; init; }

    /// <summary>The flags, as one text. A flag that the client does not know is left out (D549).</summary>
    public required MessageFlags Flags { get; init; }

    /// <summary>Gives the body of a summary (D228).</summary>
    /// <param name="summary">The summary.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The summary is null.</exception>
    public static OutgoingMessageSummaryResponse From(OutgoingMessageSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return new OutgoingMessageSummaryResponse
        {
            Delivery = DeliveryStateBody.From(summary.Delivery),
            SourceMessageId = summary.SourceMessageId,
            Tenant = summary.Tenant?.Value,
            Type = summary.Type.Name,
            Channel = summary.Channel.Name,
            Target = DeliveryTargetBody.From(summary.Target),
            ContentType = summary.ContentType,
            ContentVersion = summary.ContentVersion,
            Flags = summary.Flags,
        };
    }

    /// <summary>
    /// Gives the summary of the body. No delivery state, a tenant or a name that is not valid, no target, a target with no id,
    /// or no content type gives <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The summary, or an error.</returns>
    public FailureOr<OutgoingMessageSummary> ToSummary()
    {
        var tenant = WireValues.TenantOf(Tenant);
        var type = WireValues.MessageTypeOf(Type);
        var channel = WireValues.ChannelOf(Channel);
        return (tenant.Failure ?? type.Failure ?? channel.Failure) is { } invalid ? invalid
            : Delivery is null ? WireValues.Invalid("An outgoing message of the response must have a delivery state, not null.")
            : Target?.Id is null ? WireValues.Invalid($"The target of the outgoing message {Delivery.Id} must have an id. It is null.")
            : ContentType is null ? WireValues.Invalid($"The outgoing message {Delivery.Id} of the response must have a content type. It is null.")
            : new OutgoingMessageSummary
            {
                Delivery = Delivery.ToState(),
                SourceMessageId = SourceMessageId,
                Tenant = tenant.Value,
                Type = type.Value,
                Channel = channel.Value,
                Target = Target.ToTarget(),
                ContentType = ContentType,
                ContentVersion = ContentVersion,
                Flags = Flags,
            };
    }
}

/// <summary>One page of messages, newest first (D112, D291).</summary>
/// <typeparam name="T">The summary type.</typeparam>
[Equatable]
public sealed partial record MessagePageResponse<T>
{
    /// <summary>The messages.</summary>
    [SequenceEquality]
    public required IReadOnlyList<T> Items { get; init; }

    /// <summary>The cursor text of the next page, <c>{CreatedAtUtc}_{Id}</c>, or null for the last page.</summary>
    public required string? Next { get; init; }
}

/// <summary>The body of <c>GET {prefix}/outbox/{id}</c>: the summary, the route trace, and the publish tries, with no envelope (D109, D291).</summary>
[Equatable]
public sealed partial record OutgoingMessageDetailResponse
{
    /// <summary>The summary.</summary>
    public required OutgoingMessageSummaryResponse Summary { get; init; }

    /// <summary>The route trace as the JSON of its registered trace type, or null.</summary>
    public required JsonElement? Trace { get; init; }

    /// <summary>The publish tries, in the order of their numbers.</summary>
    [SequenceEquality]
    public required IReadOnlyList<PublishTryBody> Tries { get; init; }

    /// <summary>Gives the body of a detail, with the JSON text of the trace as a JSON value (D228, D290).</summary>
    /// <param name="detail">The detail.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The detail is null.</exception>
    /// <exception cref="JsonException">The trace is not JSON text.</exception>
    public static OutgoingMessageDetailResponse From(OutgoingMessageDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return new OutgoingMessageDetailResponse
        {
            Summary = OutgoingMessageSummaryResponse.From(detail.Summary),
            Trace = JsonOf(detail.Trace),
            Tries = [.. detail.Tries.Select(PublishTryBody.From)],
        };
    }

    /// <summary>
    /// Gives the detail of the body, with the trace as its JSON text. No summary, a summary that is not valid, no list of tries,
    /// or a null try gives <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The detail, or an error.</returns>
    public FailureOr<OutgoingMessageDetail> ToDetail()
    {
        var summary = Summary?.ToSummary() ?? WireValues.Invalid("The detail of an outgoing message must have a summary, not null.");
        return summary.IsFailure ? summary.Failure
            : Tries is null || Tries.Contains(null!) ? WireValues.Invalid("The detail of an outgoing message must have a list of tries with no null try.")
            : new OutgoingMessageDetail(summary.Value, Trace?.GetRawText(), [.. Tries.Select(static publishTry => publishTry.ToTry())]);
    }

    private static JsonElement? JsonOf(string? trace)
    {
        if (trace is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(trace);
        return document.RootElement.Clone();
    }
}
