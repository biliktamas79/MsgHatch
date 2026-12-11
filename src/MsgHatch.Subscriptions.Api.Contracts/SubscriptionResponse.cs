using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>One stored subscription in a response body, with the field names of <see cref="SubscriptionRequest"/>.</summary>
public sealed record SubscriptionResponse
{
    /// <summary>The id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The revision. A <c>PUT</c> gives it back.</summary>
    public required int Revision { get; init; }

    /// <summary>The level of the owner.</summary>
    public required SubscriptionLevel Level { get; init; }

    /// <summary>The company of a company owner, else null.</summary>
    public required string? CompanyId { get; init; }

    /// <summary>The user of a user owner, else null.</summary>
    public required string? UserId { get; init; }

    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>A channel subscription or an opt-out.</summary>
    public required SubscriptionKind Kind { get; init; }

    /// <summary>The channel, or null for an opt-out for all channels.</summary>
    public required string? Channel { get; init; }

    /// <summary>The settings of the channel as the JSON of their settings type, or null for an opt-out.</summary>
    public required JsonElement? Settings { get; init; }

    /// <summary>The recipients.</summary>
    public required SubscriptionRecipientsBody Recipients { get; init; }

    /// <summary>True for a mandatory subscription (D88).</summary>
    public required bool Mandatory { get; init; }

    /// <summary>The time of the create.</summary>
    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>The time of the last change.</summary>
    public required DateTime LastModifiedAtUtc { get; init; }

    /// <summary>Gives the body of a stored subscription (D228).</summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="registry">The content type registry, which gives the JSON of the settings type.</param>
    /// <returns>The body.</returns>
    public static SubscriptionResponse From(Subscription subscription, IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(registry);
        return new SubscriptionResponse
        {
            Id = subscription.Id,
            Revision = subscription.Revision,
            Level = subscription.Owner.Level,
            CompanyId = subscription.Owner.Company?.Value,
            UserId = subscription.Owner.User?.Value,
            MessageType = subscription.Type.Name,
            Kind = subscription.Kind,
            Channel = subscription.Channel?.Name,
            Settings = subscription.Settings is null ? null : SettingsJson.Write(registry, subscription.Settings),
            Recipients = SubscriptionRecipientsBody.From(subscription.Recipients),
            Mandatory = subscription.Mandatory,
            CreatedAtUtc = subscription.CreatedAtUtc,
            LastModifiedAtUtc = subscription.LastModifiedAtUtc,
        };
    }

    /// <summary>
    /// Gives the subscription of the body. A value that is not valid gives <see cref="FailureTypes.SerializationFailed"/>, and the
    /// settings of a channel with no registered settings type give <see cref="JsonChannelSettings"/> (D228, D229).
    /// </summary>
    /// <param name="registry">The content type registry, which gives the settings type of the channel.</param>
    /// <returns>The subscription, or an error.</returns>
    public FailureOr<Subscription> ToSubscription(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var owner = WireValues.OwnerOf(Level, CompanyId, UserId);
        var type = WireValues.MessageTypeOf(MessageType);
        var channel = WireValues.OptionalChannelOf(Channel);
        var recipients = Recipients is null ? WireValues.Invalid($"Subscription {Id} must have the field recipients. It is null.") : Recipients.ToRecipientsOfAResponse();
        var error = owner.Failure ?? type.Failure ?? channel.Failure ?? recipients.Failure;
        if (error is not null)
        {
            return error;
        }

        var settings = SettingsOf(registry, channel.Value);
        return settings.IsFailure
            ? settings.Failure
            : new Subscription(
                Id, Revision, owner.Value, type.Value, Kind, channel.Value, settings.Value, recipients.Value, Mandatory, CreatedAtUtc, LastModifiedAtUtc);
    }

    private FailureOr<ChannelSettings?> SettingsOf(IContentTypeRegistry registry, Domain.Identity.ChannelId? channel)
    {
        if (Settings is not { } json)
        {
            return (ChannelSettings?)null;
        }

        if (channel is not { } id)
        {
            return WireValues.Invalid($"Subscription {Id} has settings, so it must have a channel. The field channel is null.");
        }

        var settings = SettingsJson.ReadFromTheWire(registry, settingsType: null, id, json);
        return settings.IsFailure ? settings.Failure : settings.Value;
    }
}
