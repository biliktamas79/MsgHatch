using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>
/// The body of <c>POST {prefix}</c> and <c>PUT {prefix}/{id}</c>: a subscription draft, and for the update the revision that
/// the caller read (section 4.17). The <c>/me</c> routes ignore the owner fields, and use the signed-in user (D154).
/// </summary>
/// <remarks>
/// The request context refuses a member that the record does not have (D549). So a later optional member has a default and
/// <c>[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]</c>, and a client that does not use it can call an older server.
/// </remarks>
/// <param name="MessageType">The message type.</param>
/// <param name="Kind">A channel subscription or an opt-out.</param>
/// <param name="Level">The level of the owner. The routes with no <c>/me</c> need it.</param>
/// <param name="CompanyId">The company of a company owner.</param>
/// <param name="UserId">The user of a user owner.</param>
/// <param name="Channel">The channel, or null for an opt-out for all channels.</param>
/// <param name="Settings">
/// The settings of the channel, read as the newest registered settings type of the channel, for example
/// <c>{ "language": "hu", "format": "PlainText" }</c> for <c>Email</c>.
/// </param>
/// <param name="Recipients">The recipients, or null for the scope users.</param>
/// <param name="Mandatory">True for a mandatory subscription (D88).</param>
/// <param name="Revision">The revision that the caller read. <c>PUT</c> needs it, and <c>POST</c> ignores it.</param>
/// <param name="SettingsType">
/// The content type of the settings, for example <c>Settings:Email</c>, which the server reads the settings with, so that
/// the settings of the type of another channel give the error of the manager (D247). Null for no settings, for
/// <see cref="JsonChannelSettings"/>, and for a caller that gives none: the server then reads the settings with the newest
/// settings type of the channel.
/// </param>
public sealed record SubscriptionRequest(
    string MessageType,
    SubscriptionKind Kind,
    SubscriptionLevel? Level = null,
    string? CompanyId = null,
    string? UserId = null,
    string? Channel = null,
    JsonElement? Settings = null,
    SubscriptionRecipientsBody? Recipients = null,
    bool Mandatory = false,
    int? Revision = null,
    string? SettingsType = null)
{
    /// <summary>Gives the body of a draft (D228).</summary>
    /// <param name="draft">The draft.</param>
    /// <param name="registry">The content type registry, which gives the JSON of the settings type.</param>
    /// <param name="revision">The revision that the caller read, for an update.</param>
    /// <returns>The body.</returns>
    public static SubscriptionRequest From(SubscriptionDraft draft, IContentTypeRegistry registry, int? revision = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(registry);
        return new SubscriptionRequest(
            draft.Type.Name, draft.Kind, draft.Owner.Level, draft.Owner.Company?.Value, draft.Owner.User?.Value, draft.Channel?.Name,
            draft.Settings is null ? null : SettingsJson.Write(registry, draft.Settings),
            draft.Recipients is null ? null : SubscriptionRecipientsBody.From(draft.Recipients), draft.Mandatory, revision,
            draft.Settings is null ? null : SettingsJson.ContentTypeOf(registry, draft.Settings));
    }

    /// <summary>
    /// Gives the draft of the body. A value that is not valid gives <see cref="FailureTypes.SerializationFailed"/>, the settings
    /// have the type of <see cref="SettingsType"/> when the registry has it (D247), and the settings of a channel with no
    /// registered settings type give <see cref="JsonChannelSettings"/> (D228, D229).
    /// </summary>
    /// <param name="registry">The content type registry, which gives the settings type of the channel.</param>
    /// <returns>The draft, or an error.</returns>
    public FailureOr<SubscriptionDraft> ToDraft(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var owner = Level is { } level ? WireValues.OwnerOf(level, CompanyId, UserId) : WireValues.Invalid("The field level of a draft must give the level of its owner: Default, Company, or User. It is null.");
        var type = WireValues.MessageTypeOf(MessageType);
        var kind = WireValues.EnumOf(Kind, "kind");
        var channel = WireValues.OptionalChannelOf(Channel);
        var recipients = Recipients?.ToRecipients();
        var error = owner.Failure ?? type.Failure ?? kind.Failure ?? channel.Failure ?? recipients?.Failure;
        if (error is not null)
        {
            return error;
        }

        var settings = SettingsOf(registry, channel.Value);
        return settings.IsFailure
            ? settings.Failure
            : new SubscriptionDraft
            {
                Owner = owner.Value,
                Type = type.Value,
                Kind = Kind,
                Channel = channel.Value,
                Settings = settings.Value,
                Recipients = recipients?.Value,
                Mandatory = Mandatory,
            };
    }

    private FailureOr<ChannelSettings?> SettingsOf(IContentTypeRegistry registry, Domain.Identity.ChannelId? channel)
    {
        if (Settings is not { } json)
        {
            return (ChannelSettings?)null;
        }

        if (channel is not { } id)
        {
            return WireValues.Invalid("A draft with settings must have a channel. The field settings is set, and the field channel is null.");
        }

        var settings = SettingsJson.ReadFromTheWire(registry, SettingsType, id, json);
        return settings.IsFailure ? settings.Failure : settings.Value;
    }
}

/// <summary>The recipients of a subscription in a request or a response body (D89).</summary>
/// <param name="Kind">The kind of the recipients.</param>
/// <param name="Users">The named users, only for <see cref="RecipientKind.NamedUsers"/>.</param>
[Equatable]
public sealed partial record SubscriptionRecipientsBody(RecipientKind Kind, [property: SequenceEquality] IReadOnlyList<string>? Users = null)
{
    /// <summary>Gives the body of the recipients (D228).</summary>
    /// <param name="recipients">The recipients.</param>
    /// <returns>The body.</returns>
    public static SubscriptionRecipientsBody From(SubscriptionRecipients recipients)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        return new SubscriptionRecipientsBody(recipients.Kind, [.. recipients.Users.Select(static user => user.Value)]);
    }

    /// <summary>
    /// Gives the recipients of a request body. An unknown kind, and a value that is not valid, give
    /// <see cref="FailureTypes.SerializationFailed"/> (D228, D549).
    /// </summary>
    /// <returns>The recipients, or an error.</returns>
    public FailureOr<SubscriptionRecipients> ToRecipients()
    {
        var users = Users ?? [];
        return Kind switch
        {
            RecipientKind.ScopeUsers when users.Count == 0 => SubscriptionRecipients.ScopeUsers,
            RecipientKind.Company when users.Count == 0 => SubscriptionRecipients.Company,
            RecipientKind.Addresses when users.Count == 0 => SubscriptionRecipients.Addresses,
            RecipientKind.NamedUsers => UsersOf(users).ThenIfSuccess(static ids => FailureOr<SubscriptionRecipients>.ForValue(SubscriptionRecipients.ForUsers(ids))),
            _ => WireValues.Invalid(
                $"The recipients must be ScopeUsers, Company, or Addresses with no users, or NamedUsers. They are {Kind} with {users.Count} users."),
        };
    }

    /// <summary>
    /// Gives the recipients of a response body. An unknown kind gives the recipients of this kind with the users of the body,
    /// for example the kind -1 of a name that a newer server wrote (D549). A known kind follows <see cref="ToRecipients"/>.
    /// </summary>
    /// <returns>The recipients, or an error.</returns>
    public FailureOr<SubscriptionRecipients> ToRecipientsOfAResponse() =>
        Kind is RecipientKind.ScopeUsers or RecipientKind.Company or RecipientKind.Addresses or RecipientKind.NamedUsers
            ? ToRecipients()
            : UsersOf(Users ?? []).ThenIfSuccess(ids => FailureOr<SubscriptionRecipients>.ForValue(new SubscriptionRecipients(Kind, ids)));

    private static FailureOr<IReadOnlyList<Domain.Identity.UserId>> UsersOf(IReadOnlyList<string> users)
    {
        var ids = new Domain.Identity.UserId[users.Count];
        for (var index = 0; index < users.Count; index++)
        {
            var id = WireValues.UserOf(users[index]);
            if (id.IsFailure)
            {
                return id.Failure;
            }

            ids[index] = id.Value;
        }

        return ids;
    }
}
