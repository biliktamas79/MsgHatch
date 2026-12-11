using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.AspNetCore;

/// <summary>
/// Reads the queries and the bodies of the delivery endpoints into the queries of <see cref="IDeliveryQueries"/> and
/// <see cref="IDeliveryCommands"/> (section 4.19). Each value from outside is checked: an invalid value gives
/// <see cref="FailureTypes.ValidationFailed"/>, and so 400. A cursor is the text <c>{CreatedAtUtc}_{Id}</c>, with the time in the
/// format of D57.
/// </summary>
internal static class DeliveryRequestValues
{
    private const DateTimeStyles _utc = DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal;

    public static FailureOr<MessageCursor> CursorOf(string text) =>
        DeliveryApiRoutes.TryParseCursor(text, out var cursor)
            ? cursor
            : Invalid("The query parameter after must be a cursor of the form {CreatedAtUtc}_{Id}. Use the value of next of the previous page.");

    public static FailureOr<ChannelId> ChannelOf(string name) => ChannelId.Create(name);

    public static FailureOr<TrafficQuery> TrafficQueryOf(IQueryCollection query)
    {
        var from = Optional(query, DeliveryApiRoutes.Query.CreatedFromUtc, TimeOf);
        var to = Optional(query, DeliveryApiRoutes.Query.CreatedToUtc, TimeOf);
        var status = Optional(query, DeliveryApiRoutes.Query.Status, EnumOf<DeliveryStatus>);
        var includeTest = Optional(query, DeliveryApiRoutes.Query.IncludeTest, BoolOf);
        return from.Failure ?? to.Failure ?? status.Failure ?? includeTest.Failure
            ?? (FailureOr<TrafficQuery>)new TrafficQuery
            {
                CreatedFromUtc = from.Value,
                CreatedToUtc = to.Value,
                Status = status.Value,
                IncludeTest = includeTest.Value ?? false,
            };
    }

    public static FailureOr<InboxQuery> InboxQueryOf(IQueryCollection query)
    {
        var shared = SharedOf(query);
        return shared.IsFailure ? shared.Failure! : shared.Value.ToInbox();
    }

    public static FailureOr<OutboxQuery> OutboxQueryOf(IQueryCollection query)
    {
        var shared = SharedOf(query);
        var channel = Optional(query[DeliveryApiRoutes.Query.Channel], ChannelOf);
        var target = TargetOf(First(query[DeliveryApiRoutes.Query.TargetKind]), First(query[DeliveryApiRoutes.Query.TargetId]));
        var source = Optional(query, DeliveryApiRoutes.Query.SourceMessageId, GuidOf);
        return shared.Failure ?? channel.Failure ?? target.Failure ?? source.Failure
            ?? (FailureOr<OutboxQuery>)shared.Value.ToOutbox(channel.Value, target.Value, source.Value);
    }

    public static FailureOr<InboxQuery> InboxQueryOf(InboxFilterRequest body)
    {
        var type = Optional(body.MessageType, MessageTypeOf);
        return type.Failure ?? (FailureOr<InboxQuery>)new InboxQuery
        {
            Ids = body.Ids,
            Status = body.Status,
            Type = type.Value,
            CreatedFromUtc = Utc(body.CreatedFromUtc),
            CreatedToUtc = Utc(body.CreatedToUtc),
            DueBeforeUtc = Utc(body.DueBeforeUtc),
            IncludeTest = body.IncludeTest,
        };
    }

    public static FailureOr<OutboxQuery> OutboxQueryOf(OutboxFilterRequest body)
    {
        var type = Optional(body.MessageType, MessageTypeOf);
        var channel = Optional(body.Channel, ChannelOf);
        var target = TargetOf(body.TargetKind?.ToString(), body.TargetId);
        return type.Failure ?? channel.Failure ?? target.Failure ?? (FailureOr<OutboxQuery>)new OutboxQuery
        {
            Ids = body.Ids,
            Status = body.Status,
            Type = type.Value,
            Channel = channel.Value,
            Target = target.Value,
            SourceMessageId = body.SourceMessageId,
            CreatedFromUtc = Utc(body.CreatedFromUtc),
            CreatedToUtc = Utc(body.CreatedToUtc),
            DueBeforeUtc = Utc(body.DueBeforeUtc),
            IncludeTest = body.IncludeTest,
        };
    }

    /// <summary>A time of a body in UTC. A time with no zone is UTC.</summary>
    public static DateTime Utc(DateTime time) =>
        time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();

    private static DateTime? Utc(DateTime? time) => time is { } value ? Utc(value) : null;

    private static FailureOr<SharedFilters> SharedOf(IQueryCollection query)
    {
        var ids = IdsOf(query[DeliveryApiRoutes.Query.Ids]);
        var status = Optional(query, DeliveryApiRoutes.Query.Status, EnumOf<DeliveryStatus>);
        var type = Optional(query[DeliveryApiRoutes.Query.MessageType], MessageTypeOf);
        var from = Optional(query, DeliveryApiRoutes.Query.CreatedFromUtc, TimeOf);
        var to = Optional(query, DeliveryApiRoutes.Query.CreatedToUtc, TimeOf);
        var dueBefore = Optional(query, DeliveryApiRoutes.Query.DueBeforeUtc, TimeOf);
        var includeTest = Optional(query, DeliveryApiRoutes.Query.IncludeTest, BoolOf);
        var limit = Optional(query, DeliveryApiRoutes.Query.Limit, IntOf);
        var after = Optional(query[DeliveryApiRoutes.Query.After], CursorOf);
        return ids.Failure ?? status.Failure ?? type.Failure ?? from.Failure ?? to.Failure ?? dueBefore.Failure ?? includeTest.Failure
            ?? limit.Failure ?? after.Failure
            ?? (FailureOr<SharedFilters>)new SharedFilters(
                ids.Value, status.Value, type.Value, from.Value, to.Value, dueBefore.Value, includeTest.Value ?? false,
                limit.Value ?? 50, after.Value);
    }

    private static FailureOr<IReadOnlyList<Guid>?> IdsOf(StringValues values)
    {
        if (values.Count == 0)
        {
            return FailureOr<IReadOnlyList<Guid>?>.ForValue(null);
        }

        var ids = new Guid[values.Count];
        for (var index = 0; index < ids.Length; index++)
        {
            if (!Guid.TryParse(values[index], out ids[index]))
            {
                return Invalid($"Each value of {DeliveryApiRoutes.Query.Ids} must be a GUID. The value at the index {index} is not one.");
            }
        }

        return FailureOr<IReadOnlyList<Guid>?>.ForValue(ids);
    }

    private static FailureOr<DeliveryTarget?> TargetOf(string? kind, string? id) =>
        (kind, id) switch
        {
            (null, null) => (DeliveryTarget?)null,
            ({ } kindText, _) => EnumOf<DeliveryTargetKind>(DeliveryApiRoutes.Query.TargetKind, kindText).ThenIfSuccess(valid => TargetOf(valid, id)),
            _ => Invalid("targetKind must have a value when targetId has one."),
        };

    private static FailureOr<DeliveryTarget?> TargetOf(DeliveryTargetKind kind, string? id) =>
        (kind, id) switch
        {
            (DeliveryTargetKind.Tenant, null or "") => new DeliveryTarget(kind, ""),
            (DeliveryTargetKind.Addresses, _) => new DeliveryTarget(kind, id ?? ""),
            (not DeliveryTargetKind.Tenant, { Length: > 0 }) => new DeliveryTarget(kind, id),
            _ => Invalid($"targetId must match the targetKind {kind}. A Tenant target must have no targetId, an Addresses target has one or none (D352), and each other target must have one."),
        };

    private static FailureOr<T?> Optional<T>(StringValues values, Func<string, FailureOr<T>> parse)
        where T : struct =>
        Optional(First(values), parse);

    private static FailureOr<T?> Optional<T>(IQueryCollection query, string parameter, Func<string, string, FailureOr<T>> parse)
        where T : struct =>
        Optional(First(query[parameter]), text => parse(parameter, text));

    private static FailureOr<T?> Optional<T>(string? value, Func<string, FailureOr<T>> parse)
        where T : struct
    {
        if (value is null)
        {
            return (T?)null;
        }

        var parsed = parse(value);
        return parsed.IsFailure ? parsed.Failure! : parsed.Value;
    }

    private static string? First(StringValues values) => values.Count == 0 ? null : values[0];

    public static FailureOr<MessageType> MessageTypeOf(string name) => MessageType.Create(name);

    private static FailureOr<T> EnumOf<T>(string parameter, string text)
        where T : struct, Enum =>
        Enum.GetNames<T>().Contains(text, StringComparer.Ordinal)
            ? Enum.Parse<T>(text)
            : Invalid($"{parameter} must be one of the {typeof(T).Name} names {string.Join(", ", Enum.GetNames<T>())}, with the same case. Its value has {text.Length} characters.");

    private static FailureOr<DateTime> TimeOf(string parameter, string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, _utc, out var time)
            ? time
            : Invalid($"{parameter} must be an ISO 8601 date and time, for example 2030-01-01T00:00:00Z.");

    private static FailureOr<bool> BoolOf(string parameter, string text) =>
        bool.TryParse(text, out var value) ? value : Invalid($"{parameter} must be true or false.");

    private static FailureOr<int> IntOf(string parameter, string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : Invalid($"{parameter} must be a whole number of at most 2147483647, with only the digits 0 to 9.");

    private static FailureOr<Guid> GuidOf(string parameter, string text) =>
        Guid.TryParse(text, out var id) ? id : Invalid($"{parameter} must be a GUID.");

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);

    private sealed record SharedFilters(
        IReadOnlyList<Guid>? Ids, DeliveryStatus? Status, MessageType? Type, DateTime? CreatedFromUtc, DateTime? CreatedToUtc,
        DateTime? DueBeforeUtc, bool IncludeTest, int Limit, MessageCursor? After)
    {
        public InboxQuery ToInbox() => new()
        {
            Ids = Ids,
            Status = Status,
            Type = Type,
            CreatedFromUtc = CreatedFromUtc,
            CreatedToUtc = CreatedToUtc,
            DueBeforeUtc = DueBeforeUtc,
            IncludeTest = IncludeTest,
            Limit = Limit,
            After = After,
        };

        public OutboxQuery ToOutbox(ChannelId? channel, DeliveryTarget? target, Guid? sourceMessageId) =>
            new()
            {
                Ids = Ids,
                Status = Status,
                Type = Type,
                Channel = channel,
                Target = target,
                SourceMessageId = sourceMessageId,
                CreatedFromUtc = CreatedFromUtc,
                CreatedToUtc = CreatedToUtc,
                DueBeforeUtc = DueBeforeUtc,
                IncludeTest = IncludeTest,
                Limit = Limit,
                After = After,
            };
    }
}
