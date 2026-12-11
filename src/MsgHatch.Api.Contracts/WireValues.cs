using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Api.Contracts;

/// <summary>The checks of the names in a response body, which give <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
internal static class WireValues
{
    public static Failure Invalid(string message) => new(FailureTypes.SerializationFailed, message);

    public static FailureOr<ChannelId> ChannelOf(string? name) => NameOf(name, "channel", static valid => new ChannelId(valid));

    public static FailureOr<MessageType> MessageTypeOf(string? name) => NameOf(name, "message type", static valid => new MessageType(valid));

    /// <summary>Gives the tenant of a body, or null for a body with no tenant.</summary>
    public static FailureOr<TenantId?> TenantOf(string? id)
    {
        if (id is null)
        {
            return FailureOr<TenantId?>.ForValue(null);
        }

        var tenant = TenantId.Create(id);
        return tenant.IsFailure ? Invalid($"The response must hold a valid tenant id. {tenant.Failure.Message}") : tenant.Value;
    }

    public static FailureOr<IReadOnlyList<ChannelId>> ChannelsOf(IReadOnlyList<string>? names)
    {
        if (names is null)
        {
            return Invalid("A message type of the response must have a list of channels and a list of disabled channels, not null.");
        }

        var channels = new ChannelId[names.Count];
        for (var index = 0; index < channels.Length; index++)
        {
            var channel = ChannelOf(names[index]);
            if (channel.IsFailure)
            {
                return channel.Failure;
            }

            channels[index] = channel.Value;
        }

        return channels;
    }

    private static FailureOr<T> NameOf<T>(string? name, string kind, Func<string, T> create)
    {
        if (name is null)
        {
            return Invalid($"A {kind} of the response must have a name, not null.");
        }

        try
        {
            return create(name);
        }
        catch (ArgumentException exception)
        {
            return Invalid($"The response must hold a valid {kind} name. {exception.Message}");
        }
    }
}
