using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.AdminUI.Blazor;

internal static class SubscriptionTexts
{
    public static string OwnerOf(SubscriptionOwner owner) => owner.Level switch
    {
        SubscriptionLevel.Company => $"Company {owner.Company?.Value}",
        SubscriptionLevel.User => $"User {owner.User?.Value}",
        _ => "Default",
    };

    public static string RecipientsOf(SubscriptionRecipients recipients) => recipients.Kind switch
    {
        RecipientKind.Company => "Company",
        RecipientKind.NamedUsers => $"{recipients.Users.Count} named users",
        RecipientKind.Addresses => "Addresses",
        RecipientKind.ScopeUsers => "Scope users",
        _ => EnumTexts.Unknown,
    };

    public static string? OptionalOf(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static IEnumerable<string> LinesOf(string value) =>
        value.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static FailureOr<MessageType> MessageTypeOf(string name) => MessageType.Create(name.Trim());

    public static FailureOr<ChannelId> ChannelOf(string name) => ChannelId.Create(name.Trim());

    public static FailureOr<IReadOnlyList<UserId>> UsersOf(string lines)
    {
        var users = new List<UserId>();
        foreach (var line in LinesOf(lines))
        {
            var user = UserId.Create(line);
            if (user.IsFailure)
            {
                return user.Failure;
            }

            users.Add(user.Value);
        }

        return users;
    }

    public static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
