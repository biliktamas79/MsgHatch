using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>
/// Checks each value of a body from the wire, as each value from outside (D228). A value that is not valid gives
/// <see cref="FailureTypes.SerializationFailed"/>, because the other side wrote a body that the contract does not allow.
/// </summary>
internal static class WireValues
{
    public static FailureOr<MessageType> MessageTypeOf(string name) => NameOf(name, static valid => new MessageType(valid), "message type");

    public static FailureOr<ChannelId> ChannelOf(string name) => NameOf(name, static valid => new ChannelId(valid), "channel");

    public static FailureOr<ChannelId?> OptionalChannelOf(string? name)
    {
        if (name is null)
        {
            return (ChannelId?)null;
        }

        var channel = ChannelOf(name);
        return channel.IsFailure ? channel.Failure : channel.Value;
    }

    public static FailureOr<UserId> UserOf(string id) => Checked(UserId.Create(id), "user id");

    public static FailureOr<CompanyId> CompanyOf(string id) => Checked(CompanyId.Create(id), "company id");

    public static FailureOr<SubscriptionOwner> OwnerOf(SubscriptionLevel level, string? companyId, string? userId) =>
        (level, companyId, userId) switch
        {
            (SubscriptionLevel.Default, null, null) => SubscriptionOwner.Default,
            (SubscriptionLevel.Company, { } company, null) => CompanyOf(company).ThenIfSuccess<SubscriptionOwner>(static id => SubscriptionOwner.ForCompany(id)),
            (SubscriptionLevel.User, null, { } user) => UserOf(user).ThenIfSuccess<SubscriptionOwner>(static id => SubscriptionOwner.ForUser(id)),
            _ => Invalid(
                $"The owner must have the level Default, Company, or User, and only the id of its level: no id for Default, a companyId for Company, and a userId for User. It has the level {level}, {(companyId is null ? "no" : "a")} companyId, and {(userId is null ? "no" : "a")} userId."),
        };

    public static FailureOr<T> EnumOf<T>(T value, string field)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : Invalid($"The {field} must be one of {string.Join(", ", Enum.GetNames<T>())}. It is {value}.");

    public static Failure Invalid(string message) => new(FailureTypes.SerializationFailed, message);

    private static FailureOr<T> Checked<T>(FailureOr<T> created, string field) =>
        created.IsFailure ? Invalid($"The {field} in the body is not valid. {created.Failure.Message}") : created;

    private static FailureOr<T> NameOf<T>(string name, Func<string, T> create, string field)
    {
        try
        {
            return create(name);
        }
        catch (ArgumentException exception)
        {
            return Invalid($"The {field} in the body is not valid. {exception.Message}");
        }
    }
}
