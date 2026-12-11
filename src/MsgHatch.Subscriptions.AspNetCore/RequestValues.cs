using System.Globalization;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Api.Contracts;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.AspNetCore;

/// <summary>
/// Checks the texts of a query or a body, as each value from outside (section 4.4). An invalid value gives
/// <see cref="FailureTypes.ValidationFailed"/>, and so 400.
/// </summary>
internal static class RequestValues
{
    public static FailureOr<T?> Optional<T>(string? value, Func<string, FailureOr<T>> parse)
        where T : struct
    {
        if (value is null)
        {
            return (T?)null;
        }

        var parsed = parse(value);
        return parsed.IsFailure ? parsed.Failure : parsed.Value;
    }

    public static FailureOr<int> LimitOf(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
            ? limit
            : new Failure(FailureTypes.ValidationFailed, $"The query parameter limit must be a whole number in digits, for example 100. Its text, with {text.Length} characters, is not one.");

    public static FailureOr<Guid> CursorOf(string text) =>
        Guid.TryParse(text, out var after)
            ? after
            : new Failure(
                FailureTypes.ValidationFailed,
                $"The query parameter after must be a GUID, the field next of the previous page. Its text, with {text.Length} characters, is not a GUID.");

    public static FailureOr<MessageType> MessageTypeOf(string name) => NameOf(name, static valid => new MessageType(valid));

    public static FailureOr<ChannelId> ChannelOf(string name) => NameOf(name, static valid => new ChannelId(valid));

    public static FailureOr<SubscriptionLevel> LevelOf(string level) =>
        Enum.GetNames<SubscriptionLevel>().Contains(level, StringComparer.Ordinal)
            ? Enum.Parse<SubscriptionLevel>(level)
            : new Failure(FailureTypes.ValidationFailed, $"The query parameter level must be Default, Company, or User. It is {level}.");

    public static FailureOr<SubscriptionKind> KindOf(string kind) =>
        Enum.GetNames<SubscriptionKind>().Contains(kind, StringComparer.Ordinal)
            ? Enum.Parse<SubscriptionKind>(kind)
            : new Failure(FailureTypes.ValidationFailed, $"The query parameter kind must be Channel or OptOut. It is {kind}.");

    public static FailureOr<bool> MandatoryOf(string text) =>
        bool.TryParse(text, out var mandatory)
            ? mandatory
            : new Failure(FailureTypes.ValidationFailed, $"The query parameter mandatory must be true or false. Its text, with {text.Length} characters, is neither.");

    public static FailureOr<SubscriptionOwner> OwnerOf(SubscriptionRequest request) =>
        (request.Level, request.CompanyId, request.UserId) switch
        {
            (SubscriptionLevel.Default, null, null) => SubscriptionOwner.Default,
            (SubscriptionLevel.Company, { } company, null) =>
                CompanyId.Create(company).ThenIfSuccess<SubscriptionOwner>(static id => SubscriptionOwner.ForCompany(id)),
            (SubscriptionLevel.User, null, { } user) =>
                UserId.Create(user).ThenIfSuccess<SubscriptionOwner>(static id => SubscriptionOwner.ForUser(id)),
            _ => new Failure(
                FailureTypes.ValidationFailed,
                $"The owner must have the level Default, Company, or User, and only the id of its level: no id for Default, a companyId for Company, and a userId for User. It has the level {request.Level?.ToString() ?? "null"}, {(request.CompanyId is null ? "no" : "a")} companyId, and {(request.UserId is null ? "no" : "a")} userId."),
        };

    public static FailureOr<SubscriptionRecipients?> RecipientsOf(SubscriptionRecipientsBody? body)
    {
        if (body is null)
        {
            return (SubscriptionRecipients?)null;
        }

        var users = body.Users ?? [];
        return body.Kind switch
        {
            RecipientKind.ScopeUsers when users.Count == 0 => SubscriptionRecipients.ScopeUsers,
            RecipientKind.Company when users.Count == 0 => SubscriptionRecipients.Company,
            RecipientKind.Addresses when users.Count == 0 => SubscriptionRecipients.Addresses,
            RecipientKind.NamedUsers => NamedUsersOf(users),
            _ => new Failure(
                FailureTypes.ValidationFailed,
                $"The recipients must be ScopeUsers, Company, or Addresses with no users, or NamedUsers. They are {body.Kind} with {users.Count} users."),
        };
    }

    public static FailureOr<RoutingVerificationRequest> VerificationRequestOf(FailureOr<RoutingVerificationBody> read)
    {
        if (read.IsFailure)
        {
            return read.Failure;
        }

        var body = read.Value;
        if (body.TestUsers is null || body.Languages is null || body.Languages.Any(string.IsNullOrWhiteSpace))
        {
            return new Failure(FailureTypes.ValidationFailed, MissingVerificationListText(body));
        }

        var users = UsersOf(body.TestUsers);
        var type = Optional(body.MessageType, MessageTypeOf);
        return users.Failure ?? type.Failure ?? (FailureOr<RoutingVerificationRequest>)new RoutingVerificationRequest
        {
            TestUsers = users.Value,
            Languages = body.Languages,
            Type = type.Value,
        };
    }

    private static string MissingVerificationListText(RoutingVerificationBody body) =>
        body.TestUsers is null ? "A verification must have the list testUsers. It is null."
        : body.Languages is null ? "A verification must have the list languages. It is null."
        : $"Each language of a verification must have a name. Language {body.Languages.Index().First(static language => string.IsNullOrWhiteSpace(language.Item)).Index + 1} of {body.Languages.Count} is null, empty, or white space.";

    private static FailureOr<SubscriptionRecipients?> NamedUsersOf(IReadOnlyList<string> users)
    {
        var ids = UsersOf(users);
        return ids.IsFailure ? ids.Failure : SubscriptionRecipients.ForUsers(ids.Value);
    }

    private static FailureOr<UserId[]> UsersOf(IReadOnlyList<string> users)
    {
        var ids = new UserId[users.Count];
        for (var index = 0; index < users.Count; index++)
        {
            var id = UserId.Create(users[index]);
            if (id.IsFailure)
            {
                return id.Failure;
            }

            ids[index] = id.Value;
        }

        return ids;
    }

    private static FailureOr<T> NameOf<T>(string name, Func<string, T> create)
    {
        try
        {
            return create(name);
        }
        catch (ArgumentException exception)
        {
            return new Failure(FailureTypes.ValidationFailed, exception.Message);
        }
    }
}
