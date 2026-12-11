using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// Writes a whole <see cref="ReceivedMessage"/> or <see cref="OutgoingMessage"/> as one JSON document, and reads it
/// back as its registered closed type (section 4.5). It writes camelCase names, enum values as strings (D23), and
/// null values. It writes a route trace with the discriminator property <c>$type</c>, and it does not write
/// <see cref="OutgoingMessage.Content"/>, because the property <c>envelope</c> holds it.
/// </summary>
public sealed class MsgHatchJson
{
    private const int _currentSchemaVersion = 1;
    private const string _traceContentTypePrefix = "Trace:";

    private readonly IContentTypeRegistry _registry;
    private readonly FrozenDictionary<string, int> _newestVersions;
    private readonly FrozenDictionary<Type, ContentTypeEntry> _traceEntries;

    /// <summary>Makes the serializer for the entries of a content type registry.</summary>
    /// <param name="registry">The content type registry.</param>
    public MsgHatchJson(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
        _newestVersions = registry.Entries
            .GroupBy(static entry => entry.ContentType, StringComparer.Ordinal)
            .ToFrozenDictionary(static group => group.Key, static group => group.Max(static entry => entry.Version), StringComparer.Ordinal);
        _traceEntries = registry.Entries
            .Where(static entry => entry.ContentType.StartsWith(_traceContentTypePrefix, StringComparison.Ordinal))
            .GroupBy(static entry => entry.ClrType)
            .ToFrozenDictionary(static group => group.Key, static group => group.MaxBy(static entry => entry.Version)!);
    }

    /// <summary>Writes a received message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 JSON, or <see cref="FailureTypes.SerializationFailed"/> for an unregistered type.</returns>
    public FailureOr<byte[]> Serialize(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var entry = FindFor(message.Type.Name, message.ContentVersion, message.GetType());
        return entry.IsFailure
            ? entry.Failure
            : Write((message, entry.Value), static (writer, state) => WriteReceived(writer, state.message, state.Value));
    }

    /// <summary>Writes an outgoing message with its route trace.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 JSON, or <see cref="FailureTypes.SerializationFailed"/> for an unregistered type.</returns>
    public FailureOr<byte[]> Serialize(OutgoingMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var entry = FindFor(message.ContentType, message.ContentVersion, message.GetType());
        if (entry.IsFailure)
        {
            return entry.Failure;
        }

        var traceEntry = TraceEntryOf(message.Trace);
        return traceEntry.IsFailure
            ? traceEntry.Failure
            : Write(
                (message, entry.Value, traceEntry.Value),
                static (writer, state) => WriteOutgoing(writer, state.message, state.Item2, state.Item3));
    }

    /// <summary>
    /// Writes a route trace with the JSON type information of the newest registered version of its type, with no
    /// <c>$type</c>. The delivery queries give it as the trace of an outgoing message (D290).
    /// </summary>
    /// <param name="trace">The route trace.</param>
    /// <returns>The JSON text, or <see cref="FailureTypes.SerializationFailed"/> for an unregistered trace type.</returns>
    internal FailureOr<string> SerializeTrace(RouteTrace trace)
    {
        var entry = TraceEntryOf(trace);
        return entry.IsFailure ? entry.Failure : JsonSerializer.Serialize(trace, entry.Value!.ContentJsonTypeInfo);
    }

    /// <summary>Reads a received message as its registered closed type.</summary>
    /// <param name="utf8Json">The UTF-8 JSON.</param>
    /// <returns>
    /// The message. A version that is newer than the code, an unknown content type, or an unknown enum value gives
    /// <see cref="FailureTypes.UnsupportedVersion"/>, so an older instance leaves the message to a newer one (A-8). Invalid JSON
    /// gives <see cref="FailureTypes.SerializationFailed"/>.
    /// </returns>
    public FailureOr<ReceivedMessage> DeserializeReceived(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            using var document = JsonDocument.ParseValue(ref reader);
            return ReadReceived(document.RootElement);
        }
        catch (Exception exception) when (IsReadOrWriteFailure(exception))
        {
            return SerializationFailed(exception);
        }
    }

    /// <summary>Reads an outgoing message as its registered closed type. It ignores the properties that it does not know, for example <c>tries</c>.</summary>
    /// <param name="utf8Json">The UTF-8 JSON.</param>
    /// <returns>
    /// The message. A version that is newer than the code, an unknown content type, or an unknown enum value gives
    /// <see cref="FailureTypes.UnsupportedVersion"/>, so an older instance leaves the message to a newer one (A-8). A trace
    /// discriminator with no version, or invalid JSON, gives <see cref="FailureTypes.SerializationFailed"/>.
    /// </returns>
    public FailureOr<OutgoingMessage> DeserializeOutgoing(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            using var document = JsonDocument.ParseValue(ref reader);
            return ReadOutgoing(document.RootElement);
        }
        catch (Exception exception) when (IsReadOrWriteFailure(exception))
        {
            return SerializationFailed(exception);
        }
    }

    /// <summary>
    /// Reads the JSON array of the publish tries of one outgoing message, as a file store and a SQL store keep it
    /// (section 4.5): one object for each try with <c>tryNumber</c>, <c>startedAtUtc</c>, <c>finishedAtUtc</c>,
    /// <c>outcome</c>, <c>providerMessageId</c>, <c>providerResponse</c>, <c>errorCode</c>, <c>errorName</c>, and
    /// <c>errorMessage</c>. A try with no <c>providerResponse</c>, which an earlier version wrote, has no response (D409).
    /// </summary>
    /// <param name="outgoingMessageId">The id of the outgoing message.</param>
    /// <param name="utf8Json">The UTF-8 JSON of the array.</param>
    /// <returns>
    /// The tries in the order of the array, <see cref="FailureTypes.UnsupportedVersion"/> for an unknown outcome, or
    /// <see cref="FailureTypes.SerializationFailed"/> for invalid JSON.
    /// </returns>
    public static FailureOr<IReadOnlyList<PublishTry>> DeserializeTries(Guid outgoingMessageId, ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            using var document = JsonDocument.ParseValue(ref reader);
            return FailureOr<IReadOnlyList<PublishTry>>.ForValue(
                [.. document.RootElement.EnumerateArray().Select(publishTry => ReadTry(outgoingMessageId, publishTry))]);
        }
        catch (Exception exception) when (IsReadOrWriteFailure(exception))
        {
            return SerializationFailed(exception);
        }
    }

    private static PublishTry ReadTry(Guid outgoingMessageId, JsonElement publishTry) =>
        new()
        {
            OutgoingMessageId = outgoingMessageId,
            TryNumber = publishTry.GetProperty("tryNumber").GetInt32(),
            StartedAtUtc = publishTry.GetProperty("startedAtUtc").GetDateTime(),
            FinishedAtUtc = publishTry.GetProperty("finishedAtUtc").GetDateTime(),
            Outcome = ValueOf<PublishOutcome>(publishTry.GetProperty("outcome").GetString()!),
            ProviderMessageId = publishTry.GetProperty("providerMessageId").GetString(),
            ErrorCode = publishTry.GetProperty("errorCode") is { ValueKind: JsonValueKind.Number } errorCode ? errorCode.GetInt32() : null,
            ErrorName = publishTry.GetProperty("errorName").GetString(),
            ErrorMessage = publishTry.GetProperty("errorMessage").GetString(),
            ProviderResponse = publishTry.TryGetProperty("providerResponse", out var providerResponse) ? providerResponse.GetString() : null,
        };

    private FailureOr<ReceivedMessage> ReadReceived(JsonElement root)
    {
        var schemaVersion = ReadSchemaVersion(root);
        if (schemaVersion.IsFailure)
        {
            return schemaVersion.Failure;
        }

        var type = new MessageType(root.GetProperty("type").GetString()!);
        var contentVersion = root.GetProperty("contentVersion").GetInt32();
        var entry = Find(type.Name, contentVersion, FailureTypes.UnsupportedVersion);
        if (entry.IsFailure)
        {
            return entry.Failure;
        }

        var header = new ReceivedHeader(
            schemaVersion.Value, ReadDelivery(root.GetProperty("delivery")), ReadTenant(root.GetProperty("tenant")), type,
            contentVersion, ReadFlags(root.GetProperty("flags")), root.GetProperty("traceParent").GetString());
        var content = ReadContent(root.GetProperty("event"), entry.Value);
        return FailureOr<ReceivedMessage>.ForValue(ReceivedShapeOf(entry.Value).Create(header, content));
    }

    private FailureOr<OutgoingMessage> ReadOutgoing(JsonElement root)
    {
        var schemaVersion = ReadSchemaVersion(root);
        if (schemaVersion.IsFailure)
        {
            return schemaVersion.Failure;
        }

        var contentType = root.GetProperty("contentType").GetString()!;
        var contentVersion = root.GetProperty("contentVersion").GetInt32();
        var entry = Find(contentType, contentVersion, FailureTypes.UnsupportedVersion);
        if (entry.IsFailure)
        {
            return entry.Failure;
        }

        var trace = ReadTrace(root.GetProperty("trace"));
        if (trace.IsFailure)
        {
            return trace.Failure;
        }

        var header = new OutgoingHeader(
            schemaVersion.Value, ReadDelivery(root.GetProperty("delivery")), root.GetProperty("sourceMessageId").GetGuid(),
            ReadTenant(root.GetProperty("tenant")), new MessageType(root.GetProperty("type").GetString()!),
            new ChannelId(root.GetProperty("channel").GetString()!), ReadTarget(root.GetProperty("target")), contentType,
            contentVersion, ReadFlags(root.GetProperty("flags")), root.GetProperty("traceParent").GetString(), trace.Value);
        var content = ReadContent(root.GetProperty("envelope"), entry.Value);
        return FailureOr<OutgoingMessage>.ForValue(OutgoingShapeOf(entry.Value).Create(header, content));
    }

    private FailureOr<RouteTrace?> ReadTrace(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            return FailureOr<RouteTrace?>.ForValue(null);
        }

        var discriminator = element.GetProperty("$type").GetString() ?? string.Empty;
        var separator = discriminator.LastIndexOf('@');
        if (separator < 0
            || !int.TryParse(discriminator.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            return UnknownTraceDiscriminator(discriminator);
        }

        var entry = Find(discriminator[..separator], version, FailureTypes.UnsupportedVersion);
        if (entry.IsFailure)
        {
            return entry.Failure;
        }

        return ReadParsedPart(element, entry.Value) is RouteTrace trace
            ? trace
            : UnknownTraceDiscriminator(discriminator);
    }

    /// <summary>
    /// Finds the entry of a content type and its version. An unregistered content type gives <paramref name="unregistered"/>:
    /// <see cref="FailureTypes.UnsupportedVersion"/> for a read, because a newer version of the code can write it (A-8), and
    /// <see cref="FailureTypes.SerializationFailed"/> for a write.
    /// </summary>
    private FailureOr<ContentTypeEntry> Find(string contentType, int version, FailureType unregistered)
    {
        if (_registry.TryFind(contentType, version, out var entry))
        {
            return entry;
        }

        if (!_newestVersions.TryGetValue(contentType, out var newest))
        {
            return new Failure(
                unregistered,
                $"The content type {contentType}@{version} is not registered. Register it with {RegisterMethodOf(contentType)}.");
        }

        return version > newest
            ? new Failure(
                FailureTypes.UnsupportedVersion,
                $"The version {version} of the content type {contentType} is newer than the newest version {newest} that this code registers. Update this host to code that registers version {version}.")
            : new Failure(
                FailureTypes.SerializationFailed,
                $"The version {version} of the content type {contentType} is not registered. This code registers versions up to {newest}. Register version {version} with {UpgradeMethodOf(contentType)}.");
    }

    private static string RegisterMethodOf(string contentType) =>
        IsTraceType(contentType) ? "AddTraceType" : contentType.Contains(':', StringComparison.Ordinal) ? "AsChannel" : "AddMessage";

    private static string UpgradeMethodOf(string contentType) => IsTraceType(contentType) ? "AddTraceType" : "WithUpgrade";

    private static bool IsTraceType(string contentType) => contentType.StartsWith("Trace:", StringComparison.Ordinal);

    private FailureOr<ContentTypeEntry> FindFor(string contentType, int version, Type messageType)
    {
        var entry = Find(contentType, version, FailureTypes.SerializationFailed);
        return entry.IsSuccess && entry.Value.ClrType != messageType
            ? new Failure(
                FailureTypes.SerializationFailed,
                $"The content type {contentType}@{version} must be registered for the type {messageType.Name}. It is registered for the type {entry.Value.ClrType.Name}.")
            : entry;
    }

    private FailureOr<ContentTypeEntry?> TraceEntryOf(RouteTrace? trace)
    {
        if (trace is null)
        {
            return FailureOr<ContentTypeEntry?>.ForValue(null);
        }

        return _traceEntries.TryGetValue(trace.GetType(), out var entry)
            ? entry
            : new Failure(FailureTypes.SerializationFailed, $"The route trace type {trace.GetType().Name} is not registered. Register it with AddTraceType.");
    }

    private static FailureOr<int> ReadSchemaVersion(JsonElement root)
    {
        var version = root.GetProperty("schemaVersion").GetInt32();
        return version switch
        {
            > _currentSchemaVersion => new Failure(
                FailureTypes.UnsupportedVersion,
                $"The schema version {version} is newer than the schema version {_currentSchemaVersion} of this code. Update this host to a newer version of MsgHatch."),
            < 1 => new Failure(FailureTypes.SerializationFailed, $"schemaVersion must be 1 or more. It is {version}."),
            _ => version,
        };
    }

    private static FailureOr<byte[]> Write<TState>(TState state, Action<Utf8JsonWriter, TState> write)
    {
        try
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                write(writer, state);
            }

            return buffer.WrittenSpan.ToArray();
        }
        catch (Exception exception) when (IsReadOrWriteFailure(exception))
        {
            return SerializationFailed(exception);
        }
    }

    private static void WriteReceived(Utf8JsonWriter writer, ReceivedMessage message, ContentTypeEntry entry)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", message.SchemaVersion);
        WriteDelivery(writer, message.Delivery);
        WriteTenant(writer, message.Tenant);
        writer.WriteString("type", message.Type.Name);
        writer.WriteNumber("contentVersion", message.ContentVersion);
        writer.WriteString("flags", message.Flags.ToString());
        writer.WriteString("traceParent", message.TraceParent);
        writer.WritePropertyName("event");
        JsonSerializer.Serialize(writer, ReceivedShapeOf(entry).EventOf(message), entry.ContentJsonTypeInfo);
        writer.WriteEndObject();
    }

    private static void WriteOutgoing(
        Utf8JsonWriter writer, OutgoingMessage message, ContentTypeEntry entry, ContentTypeEntry? traceEntry)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", message.SchemaVersion);
        WriteDelivery(writer, message.Delivery);
        writer.WriteString("sourceMessageId", message.SourceMessageId);
        WriteTenant(writer, message.Tenant);
        writer.WriteString("type", message.Type.Name);
        writer.WriteString("channel", message.Channel.Name);
        writer.WriteStartObject("target");
        writer.WriteString("kind", message.Target.Kind.ToString());
        writer.WriteString("id", message.Target.Id);
        writer.WriteEndObject();
        writer.WriteString("contentType", message.ContentType);
        writer.WriteNumber("contentVersion", message.ContentVersion);
        writer.WriteString("flags", message.Flags.ToString());
        writer.WriteString("traceParent", message.TraceParent);
        writer.WritePropertyName("trace");
        WriteTrace(writer, message.Trace, traceEntry);
        writer.WritePropertyName("envelope");
        JsonSerializer.Serialize(writer, message.Content, entry.ContentJsonTypeInfo);
        writer.WriteEndObject();
    }

    private static void WriteTrace(Utf8JsonWriter writer, RouteTrace? trace, ContentTypeEntry? entry)
    {
        if (trace is null || entry is null)
        {
            writer.WriteNullValue();
            return;
        }

        var properties = JsonSerializer.SerializeToElement(trace, entry.ContentJsonTypeInfo);
        writer.WriteStartObject();
        writer.WriteString("$type", entry.Discriminator);
        foreach (var property in properties.EnumerateObject())
        {
            property.WriteTo(writer);
        }

        writer.WriteEndObject();
    }

    private static void WriteDelivery(Utf8JsonWriter writer, DeliveryState delivery)
    {
        writer.WriteStartObject("delivery");
        writer.WriteString("id", delivery.Id);
        writer.WriteString("status", delivery.Status.ToString());
        writer.WriteNumber("tryCount", delivery.TryCount);
        writer.WriteNumber("maxTryCount", delivery.MaxTryCount);
        writer.WriteString("createdAtUtc", delivery.CreatedAtUtc);
        WriteTime(writer, "lastTryAtUtc", delivery.LastTryAtUtc);
        writer.WriteString("nextTryAtUtc", delivery.NextTryAtUtc);
        WriteTime(writer, "leaseUntilUtc", delivery.LeaseUntilUtc);
        WriteTime(writer, "expiresAtUtc", delivery.ExpiresAtUtc);
        writer.WriteString("lastError", delivery.LastError);
        writer.WriteNumber("claimCount", delivery.ClaimCount);
        writer.WriteEndObject();
    }

    private static void WriteTime(Utf8JsonWriter writer, string name, DateTime? time)
    {
        if (time is { } value)
        {
            writer.WriteString(name, value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteTenant(Utf8JsonWriter writer, TenantId? tenant) =>
        writer.WriteString("tenant", tenant?.Value);

    private static DeliveryState ReadDelivery(JsonElement delivery) =>
        new()
        {
            Id = delivery.GetProperty("id").GetGuid(),
            Status = ValueOf<DeliveryStatus>(delivery.GetProperty("status").GetString()!),
            TryCount = delivery.GetProperty("tryCount").GetInt32(),
            MaxTryCount = delivery.GetProperty("maxTryCount").GetInt32(),
            CreatedAtUtc = delivery.GetProperty("createdAtUtc").GetDateTime(),
            LastTryAtUtc = ReadTime(delivery.GetProperty("lastTryAtUtc")),
            NextTryAtUtc = delivery.GetProperty("nextTryAtUtc").GetDateTime(),
            LeaseUntilUtc = ReadTime(delivery.GetProperty("leaseUntilUtc")),
            ExpiresAtUtc = ReadTime(delivery.GetProperty("expiresAtUtc")),
            LastError = delivery.GetProperty("lastError").GetString(),
            ClaimCount = ClaimCountOf(delivery),
        };

    /// <summary>A document of an earlier version has no claim count, and reads as 0, so the schema version stays 1 (D515).</summary>
    private static int ClaimCountOf(JsonElement delivery) =>
        delivery.TryGetProperty("claimCount", out var claimCount) ? claimCount.GetInt32() : 0;

    private static DateTime? ReadTime(JsonElement time) =>
        time.ValueKind == JsonValueKind.Null ? null : time.GetDateTime();

    private static TenantId? ReadTenant(JsonElement tenant) =>
        tenant.ValueKind == JsonValueKind.Null ? null : new TenantId(tenant.GetString()!);

    private static DeliveryTarget ReadTarget(JsonElement target) =>
        new(ValueOf<DeliveryTargetKind>(target.GetProperty("kind").GetString()!), target.GetProperty("id").GetString()!);

    /// <summary>
    /// Reads the names of the flags, which this class writes, or the number of the flags, which the SQLite, EF Core, and
    /// MongoDB stores give (D375).
    /// </summary>
    private static MessageFlags ReadFlags(JsonElement flags) => flags.ValueKind == JsonValueKind.Number
        ? (MessageFlags)flags.GetInt64()
        : ValueOf<MessageFlags>(flags.GetString()!);

    /// <summary>
    /// Reads the name of an enum value. A name that this code does not know throws <see cref="InvalidDataException"/>, which
    /// gives <see cref="FailureTypes.UnsupportedVersion"/>, because a newer version of MsgHatch can write it (A-8).
    /// </summary>
    private static T ValueOf<T>(string name)
        where T : struct, Enum =>
        Enum.TryParse<T>(name, out var value)
            ? value
            : throw new InvalidDataException($"{typeof(T).Name} has no value {name} in this code. Read the message with a host with newer code.");

    private static object ReadContent(JsonElement content, ContentTypeEntry entry) =>
        ReadParsedPart(content, entry) ?? throw new JsonException($"The content of {entry.Discriminator} must not be JSON null.");

    /// <summary>
    /// Reads a part of the document that the parse of the stored bytes gave: the event, the envelope, or the route trace. The
    /// position of a JSON error of this read counts from the start of the part, so the error gives only the type name (D529).
    /// </summary>
    private static object? ReadParsedPart(JsonElement part, ContentTypeEntry entry)
    {
        try
        {
            return part.Deserialize(entry.ContentJsonTypeInfo);
        }
        catch (JsonException exception)
        {
            StoreErrorTexts.MarkAsOfAParsedPart(exception);
            throw;
        }
    }

    private static bool IsReadOrWriteFailure(Exception exception) =>
        exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException
            or ArgumentException or NotSupportedException or InvalidCastException or InvalidDataException;

    /// <summary>
    /// The error of a failed read or write. A <see cref="JsonException"/> gives the name, and no text of the stored value
    /// (D498). It also gives the position for an error of the parse of the stored bytes, and not for an error of the read of
    /// a parsed part (D529). Each other type keeps its message.
    /// </summary>
    private static Failure SerializationFailed(Exception exception) =>
        new(
            exception is InvalidDataException ? FailureTypes.UnsupportedVersion : FailureTypes.SerializationFailed,
            exception is JsonException json ? StoreErrorTexts.OfJson(json) : exception.Message,
            exception);

    private static Failure UnknownTraceDiscriminator(string discriminator) =>
        new(FailureTypes.SerializationFailed, $"The route trace discriminator '{discriminator}' is not registered. Register its trace type with AddTraceType.");

    private static ReceivedShape ReceivedShapeOf(ContentTypeEntry entry) =>
        entry.Shape as ReceivedShape
        ?? throw new InvalidOperationException(
            $"The content type {entry.Discriminator} must be registered with ContentTypeEntry.ForReceivedMessage to read a received message. Its type {entry.ClrType.Name} has another registration.");

    private static OutgoingShape OutgoingShapeOf(ContentTypeEntry entry) =>
        entry.Shape as OutgoingShape
        ?? throw new InvalidOperationException(
            $"The content type {entry.Discriminator} must be registered with ContentTypeEntry.ForOutgoingMessage to read an outgoing message. Its type {entry.ClrType.Name} has another registration.");

    internal readonly record struct ReceivedHeader(
        int SchemaVersion, DeliveryState Delivery, TenantId? Tenant, MessageType Type, int ContentVersion,
        MessageFlags Flags, string? TraceParent);

    internal readonly record struct OutgoingHeader(
        int SchemaVersion, DeliveryState Delivery, Guid SourceMessageId, TenantId? Tenant, MessageType Type,
        ChannelId Channel, DeliveryTarget Target, string ContentType, int ContentVersion, MessageFlags Flags,
        string? TraceParent, RouteTrace? Trace);
}
