using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The meaningless ids of a message query or a message command for a log event (D37): the id of the call, or a filter that
/// names one thing. A list of ids gives its id only when it has one id. Each other id is null.
/// </summary>
internal readonly record struct MessageLogIds(
    Guid? OutgoingMessageId = null, Guid? MessageId = null, string? MessageType = null, string? Channel = null, string? UserId = null,
    string? CompanyId = null)
{
    public static MessageLogIds Of(InboxQuery query) => new(MessageId: SingleOf(query.Ids), MessageType: query.Type?.Name);

    public static MessageLogIds Of(OutboxQuery query)
    {
        var target = query.Target is { } given ? TargetLogIds.Of(given) : default;
        return new(SingleOf(query.Ids), query.SourceMessageId, query.Type?.Name, query.Channel?.Name, target.UserId, target.CompanyId);
    }

    public static MessageLogIds Received(Guid? id) => new(MessageId: id);

    public static MessageLogIds Outgoing(Guid? id) => new(OutgoingMessageId: id);

    public static Guid? SingleOf(IReadOnlyList<Guid>? ids) => ids is { Count: 1 } ? ids[0] : null;
}
