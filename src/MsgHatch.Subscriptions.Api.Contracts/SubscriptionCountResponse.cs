using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>One count in the body of <c>GET {prefix}/counts</c> (D377).</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Level">The level of the owner.</param>
/// <param name="Count">The number of subscriptions, at least 1.</param>
public sealed record SubscriptionCountResponse(string MessageType, SubscriptionLevel Level, int Count)
{
    /// <summary>Gives the body of a count (D228).</summary>
    /// <param name="count">The count.</param>
    /// <returns>The body.</returns>
    public static SubscriptionCountResponse From(SubscriptionCount count)
    {
        ArgumentNullException.ThrowIfNull(count);
        return new SubscriptionCountResponse(count.Type.Name, count.Level, count.Count);
    }

    /// <summary>Gives the count of the body. A value that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The count, or an error.</returns>
    public FailureOr<SubscriptionCount> ToCount()
    {
        var type = WireValues.MessageTypeOf(MessageType);
        var level = WireValues.EnumOf(Level, "level");
        return type.Failure ?? level.Failure ?? (Count < 1 ? WireValues.Invalid($"The count of the message type {MessageType} at the level {Level} must be 1 or more. It is {Count}.") : null)
            ?? (FailureOr<SubscriptionCount>)new SubscriptionCount(type.Value, Level, Count);
    }
}
