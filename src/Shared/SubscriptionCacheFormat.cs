using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The format of the cached subscriptions (D387): the UTF-8 JSON of a list of subscriptions from a source-generated
/// context, with the channel settings of <see cref="ChannelSettingsJson"/> as an object beside their content type and
/// version (D149). A distributed level of the cache stores the bytes with no serializer of the host. Each key of the format
/// ends with its version, so a version of the library never reads the format of another version. Each cache package
/// compiles this file.
/// </summary>
internal static class SubscriptionCacheFormat
{
    /// <summary>Gives the key of an entry in this format.</summary>
    public static string KeyOf(string key) => key + ":v1";

    /// <summary>Writes the subscriptions as UTF-8 JSON.</summary>
    /// <exception cref="JsonException">A settings value is not of the registered settings type of its channel.</exception>
    public static void Write(IBufferWriter<byte> target, IReadOnlyList<Subscription> subscriptions, ChannelSettingsJson settingsJson)
    {
        using var writer = new Utf8JsonWriter(target);
        JsonSerializer.Serialize(
            writer, [.. subscriptions.Select(subscription => CachedSubscription.From(subscription, settingsJson))],
            SubscriptionCacheJson.Default.CachedSubscriptionArray);
    }

    /// <summary>Reads the subscriptions of UTF-8 JSON.</summary>
    /// <exception cref="JsonException">The bytes are not a list of this format, or a subscription in it is not valid.</exception>
    /// <exception cref="ArgumentException">An id or a name in the bytes is not valid.</exception>
    public static IReadOnlyList<Subscription> Read(ReadOnlySequence<byte> source, ChannelSettingsJson settingsJson)
    {
        var reader = new Utf8JsonReader(source);
        var cached = JsonSerializer.Deserialize(ref reader, SubscriptionCacheJson.Default.CachedSubscriptionArray)
            ?? throw new JsonException("The cached subscriptions must be a JSON list. They are the JSON null.");
        return [.. cached.Select(subscription => subscription.ToSubscription(settingsJson))];
    }
}

/// <summary>One subscription of <see cref="SubscriptionCacheFormat"/>, with the owner and the recipients in its fields.</summary>
internal sealed record CachedSubscription(
    Guid Id,
    int Revision,
    SubscriptionLevel Level,
    string? Company,
    string? User,
    string Type,
    SubscriptionKind Kind,
    string? Channel,
    string? SettingsType,
    int? SettingsVersion,
    JsonElement? Settings,
    RecipientKind Recipients,
    string[] Users,
    bool Mandatory,
    DateTime CreatedAtUtc,
    DateTime LastModifiedAtUtc)
{
    public static CachedSubscription From(Subscription subscription, ChannelSettingsJson settingsJson)
    {
        var settings = subscription.Settings is { } value ? SerializedOf(subscription.Channel.GetValueOrDefault(), value, settingsJson) : null;
        return new CachedSubscription(
            subscription.Id, subscription.Revision, subscription.Owner.Level, subscription.Owner.Company?.Value, subscription.Owner.User?.Value,
            subscription.Type.Name, subscription.Kind, subscription.Channel?.Name, settings?.ContentType, settings?.Version,
            settings is null ? null : ElementOf(settings.Json), subscription.Recipients.Kind,
            [.. subscription.Recipients.Users.Select(static user => user.Value)], subscription.Mandatory, subscription.CreatedAtUtc,
            subscription.LastModifiedAtUtc);
    }

    public Subscription ToSubscription(ChannelSettingsJson settingsJson) =>
        new(
            Id, Revision, Owner(), new MessageType(Type), Kind, Channel is null ? null : new ChannelId(Channel), SettingsValue(settingsJson),
            RecipientsValue(), Mandatory, CreatedAtUtc, LastModifiedAtUtc);

    private static SerializedSettings SerializedOf(ChannelId channel, ChannelSettings settings, ChannelSettingsJson settingsJson)
    {
        var serialized = settingsJson.Serialize(channel, settings);
        return serialized.IsFailure ? throw new JsonException(serialized.Failure!.Message) : serialized.Value;
    }

    private static JsonElement ElementOf(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private SubscriptionOwner Owner() => (Level, Company, User) switch
    {
        (SubscriptionLevel.Default, null, null) => SubscriptionOwner.Default,
        (SubscriptionLevel.Company, { } company, null) => SubscriptionOwner.ForCompany(new CompanyId(company)),
        (SubscriptionLevel.User, null, { } user) => SubscriptionOwner.ForUser(new UserId(user)),
        _ => throw new JsonException(
            $"The owner of the cached subscription {Id:D} must have the level Default, Company, or User, and only the id of its level. It has the level {Level}, {(Company is null ? "no" : "a")} company, and {(User is null ? "no" : "a")} user."),
    };

    private ChannelSettings? SettingsValue(ChannelSettingsJson settingsJson)
    {
        if (Settings is not { } element)
        {
            return null;
        }

        var read = settingsJson.Deserialize(SettingsType ?? string.Empty, SettingsVersion ?? 0, element.GetRawText());
        return read.IsFailure ? throw new JsonException(read.Failure!.Message) : read.Value;
    }

    private SubscriptionRecipients RecipientsValue() => Recipients switch
    {
        RecipientKind.NamedUsers => SubscriptionRecipients.ForUsers([.. Users.Select(static user => new UserId(user))]),
        RecipientKind.Company => SubscriptionRecipients.Company,
        RecipientKind.Addresses => SubscriptionRecipients.Addresses,
        _ => SubscriptionRecipients.ScopeUsers,
    };
}

/// <summary>The JSON type information of <see cref="SubscriptionCacheFormat"/>. Names are camelCase and enum values are strings (D23).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CachedSubscription[]))]
internal sealed partial class SubscriptionCacheJson : JsonSerializerContext;
