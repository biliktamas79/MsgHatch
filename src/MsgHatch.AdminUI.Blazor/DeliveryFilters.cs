using System.Globalization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>
/// The values of the filter fields of a delivery list, as the text of their inputs (D295). The page binds each field, and
/// gives the query of the server from them. An empty field is no filter. A value that is not valid gives
/// <see cref="FailureTypes.ValidationFailed"/>, so the list shows the error in place of its rows.
/// </summary>
internal sealed class DeliveryFilters
{
    private const DateTimeStyles _utc = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;

    public string Status { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string Channel { get; set; } = string.Empty;

    public string TargetKind { get; set; } = string.Empty;

    public string TargetId { get; set; } = string.Empty;

    public string Source { get; set; } = string.Empty;

    /// <summary>The earliest creation time in UTC, from an input of the type <c>datetime-local</c>, which has no time zone.</summary>
    public DateTime? CreatedFrom { get; set; }

    /// <summary>The creation time in UTC that ends the range, from an input of the type <c>datetime-local</c>.</summary>
    public DateTime? CreatedTo { get; set; }

    public bool IncludeTest { get; set; }

    /// <summary>The earliest creation time, marked as UTC, or null.</summary>
    public DateTime? CreatedFromUtc => Utc(CreatedFrom);

    /// <summary>The creation time that ends the range, marked as UTC, or null.</summary>
    public DateTime? CreatedToUtc => Utc(CreatedTo);

    /// <summary>Sets the filters of both lists from the values of the address. A time that is not valid is no filter.</summary>
    public void SetFromAddress(string? status, string? type, string? from, string? to, bool? test)
    {
        (Status, Type) = (status ?? string.Empty, type ?? string.Empty);
        (CreatedFrom, CreatedTo, IncludeTest) = (TimeOf(from), TimeOf(to), test == true);
    }

    /// <summary>Gives the query of the outbox with a limit and a cursor.</summary>
    public FailureOr<OutboxQuery> ToOutboxQuery(int limit, MessageCursor? after)
    {
        var status = Optional(Status, StatusOf);
        var type = Optional(Type, MessageType.Create);
        var channel = Optional(Channel, ChannelId.Create);
        var target = TargetOf();
        var source = Optional<Guid>(Source, static text => Guid.TryParse(text, out var id) ? id : Invalid("The source message must be a GUID, the id of a received message."));
        return (status.Failure ?? type.Failure ?? channel.Failure ?? target.Failure ?? source.Failure) is { } invalid
            ? invalid
            : new OutboxQuery
            {
                Ids = null,
                Status = status.Value,
                Type = type.Value,
                Channel = channel.Value,
                Target = target.Value,
                SourceMessageId = source.Value,
                CreatedFromUtc = CreatedFromUtc,
                CreatedToUtc = CreatedToUtc,
                DueBeforeUtc = null,
                IncludeTest = IncludeTest,
                Limit = limit,
                After = after,
            };
    }

    /// <summary>Gives the query of the inbox with a limit and a cursor, from the status, the message type, the times, and the test flag.</summary>
    public FailureOr<InboxQuery> ToInboxQuery(int limit, MessageCursor? after)
    {
        var status = Optional(Status, StatusOf);
        var type = Optional(Type, MessageType.Create);
        return (status.Failure ?? type.Failure) is { } invalid
            ? invalid
            : new InboxQuery
            {
                Ids = null,
                Status = status.Value,
                Type = type.Value,
                CreatedFromUtc = CreatedFromUtc,
                CreatedToUtc = CreatedToUtc,
                DueBeforeUtc = null,
                IncludeTest = IncludeTest,
                Limit = limit,
                After = after,
            };
    }

    /// <summary>Gives the query of the traffic from the status, the times, and the test flag.</summary>
    public FailureOr<TrafficQuery> ToTrafficQuery()
    {
        var status = Optional(Status, StatusOf);
        return status.Failure is { } invalid ? invalid : new TrafficQuery
        {
            CreatedFromUtc = CreatedFromUtc,
            CreatedToUtc = CreatedToUtc,
            Status = status.Value,
            IncludeTest = IncludeTest,
        };
    }

    private static DateTime? TimeOf(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, _utc, out var time) ? time : null;

    private FailureOr<DeliveryTarget?> TargetOf()
    {
        var (kind, id) = (TargetKind.Trim(), TargetId.Trim());
        if (kind.Length == 0 && id.Length == 0)
        {
            return FailureOr<DeliveryTarget?>.ForValue(null);
        }

        return kind.Length == 0 ? Invalid("The target kind must have a value when the target id has one.")
            : !Enum.TryParse<DeliveryTargetKind>(kind, out var valid) || !Enum.IsDefined(valid)
                ? Invalid($"The target kind must be one of {string.Join(", ", Enum.GetNames<DeliveryTargetKind>())}, with the same case.")
            : valid == DeliveryTargetKind.Addresses || (valid == DeliveryTargetKind.Tenant) == (id.Length == 0) ? new DeliveryTarget(valid, id)
            : Invalid($"The target id must match the target kind {valid}. A Tenant target must have no id, an Addresses target has one or none (D352), and each other target must have one.");
    }

    private static FailureOr<DeliveryStatus> StatusOf(string text) =>
        Enum.TryParse<DeliveryStatus>(text, out var status) && Enum.IsDefined(status)
            ? status
            : Invalid($"The status must be one of {string.Join(", ", Enum.GetNames<DeliveryStatus>())}, with the same case.");


    private static DateTime? Utc(DateTime? time) => time is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : null;

    private static FailureOr<T?> Optional<T>(string text, Func<string, FailureOr<T>> parse)
        where T : struct
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return FailureOr<T?>.ForValue(null);
        }

        var parsed = parse(text.Trim());
        return parsed.IsFailure ? parsed.Failure : parsed.Value;
    }

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
