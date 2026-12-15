using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Persistence;

public sealed class MsgHatchJsonUnitTests
{
    private const string _specialText = "Ősz-űr \"quoted\" back\\slash <tag> & more";

    private readonly MsgHatchJson _json = new(TestContentTypes.ARegistry());

    public static TheoryData<string, string> UnknownDiscriminatorRows => new()
    {
        { "trace.$type", "not a discriminator" },
    };

    public static TheoryData<string, string> UnknownToThisCodeRows => new()
    {
        { "trace.$type", "Trace:Unknown@1" },
        { "contentType", "Test:Unknown" },
        { "delivery.status", "Bounced" },
        { "target.kind", "Robot" },
        { "flags", "Test, Urgent" },
    };

    public static TheoryData<string, string> UnreadableValueRows => new()
    {
        { "contentVersion", "0" },
        { "schemaVersion", "0" },
        { "envelope", "null" },
        { "trace.$type", "null" },
        { "trace.$type", "\"TestEvent@2\"" },
    };

    public static TheoryData<string, int> NewerOutgoingVersionRows => new()
    {
        { "contentVersion", 2 },
        { "schemaVersion", 2 },
    };

    public static TheoryData<string, int> NewerReceivedVersionRows => new()
    {
        { "contentVersion", 3 },
        { "schemaVersion", 2 },
    };

    [Fact]
    public void DeserializeTries_InvalidJson_ReturnsSerializationFailed()
    {
        // Act
        var tries = MsgHatchJson.DeserializeTries(Guid.NewGuid(), "[{\"tryNumber\":"u8);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, tries.Failure?.Type);
    }

    [Fact]
    public void DeserializeOutgoing_SerializedMessage_GivesAnEqualMessageOfTheClosedType()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(
            new TestEnvelope(_specialText), tenant: new TenantId("t1"), flags: MessageFlags.Test,
            trace: new TestTrace("TestRouter"), delivery: AFullDeliveryState());
        var json = _json.Serialize(message).Value;

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.True(read.IsSuccess);
        Assert.IsType<OutgoingMessage<TestEnvelope>>(read.Value);
        Assert.Equal(message, read.Value);
    }

    [Fact]
    public void Serialize_OutgoingMessageWithAClaimCount_WritesTheCountAsTheLastPropertyOfTheDelivery_D515()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(delivery: AFullDeliveryState());

        // Act
        var json = _json.Serialize(message).Value;

        // Assert
        using var document = JsonDocument.Parse(json);
        var delivery = document.RootElement.GetProperty("delivery");
        string[] expected =
        [
            "id", "status", "tryCount", "maxTryCount", "createdAtUtc", "lastTryAtUtc", "nextTryAtUtc", "leaseUntilUtc", "expiresAtUtc",
            "lastError", "claimCount",
        ];
        Assert.Equal(expected, delivery.EnumerateObject().Select(static p => p.Name));
        Assert.Equal(4, delivery.GetProperty("claimCount").GetInt32());
    }

    [Theory]
    [InlineData("tryCount")]
    [InlineData("claimCount")]
    public void DeserializeOutgoing_DeliveryWithNoCount_GivesSerializationFailed_D602(string count)
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(delivery: AFullDeliveryState());
        var json = WithNoDeliveryMember(_json.Serialize(message).Value, count); // a required count is missing

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal((count, (FailureType?)FailureTypes.SerializationFailed), (count, read.Failure?.Type));
    }

    [Theory]
    [InlineData("tryCount")]
    [InlineData("claimCount")]
    public void DeserializeReceived_DeliveryWithNoCount_GivesSerializationFailed_D602(string count)
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("x"), delivery: AFullDeliveryState());
        var json = WithNoDeliveryMember(_json.Serialize(message).Value, count); // a required count is missing

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal((count, (FailureType?)FailureTypes.SerializationFailed), (count, read.Failure?.Type));
    }

    [Fact]
    public void DeserializeReceived_SerializedMessageWithAClaimCount_ReadsTheCount_D515()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("x"), delivery: AFullDeliveryState());
        var json = _json.Serialize(message).Value;

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal(message.Delivery, read.Value.Delivery);
    }

    [Fact]
    public void DeserializeReceived_SerializedMessage_GivesAnEqualMessageOfTheClosedType()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(
            new TestEvent(_specialText), tenant: new TenantId("t1"), flags: MessageFlags.Test);
        var json = _json.Serialize(message).Value;

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.True(read.IsSuccess);
        Assert.IsType<ReceivedMessage<TestEvent>>(read.Value);
        Assert.Equal(message, read.Value);
    }

    [Fact]
    public void DeserializeReceived_FlagsAsANumber_ReadsEachBit_D375()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("x"), flags: MessageFlags.Test | (MessageFlags)2);
        var json = WithValue(_json.Serialize(message).Value, "flags", 3);

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal(message, read.Value);
    }

    [Fact]
    public void DeserializeOutgoing_FlagsAsANumber_ReadsEachBit_D375()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(flags: MessageFlags.Test | (MessageFlags)2);
        var json = WithValue(_json.Serialize(message).Value, "flags", 3);

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(message, read.Value);
    }

    [Fact]
    public void Serialize_OutgoingMessage_WritesCamelCaseNamesWithNullValuesAndNoContent()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage();

        // Act
        var json = _json.Serialize(message).Value;

        // Assert
        using var document = JsonDocument.Parse(json);
        string[] expected =
        [
            "schemaVersion", "delivery", "sourceMessageId", "tenant", "type", "channel", "target", "contentType",
            "contentVersion", "flags", "traceParent", "trace", "envelope",
        ];
        Assert.Equal(expected, document.RootElement.EnumerateObject().Select(static p => p.Name));
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("tenant").ValueKind);
    }

    [Fact]
    public void Serialize_ReceivedMessage_WritesCamelCaseNames()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("text"));

        // Act
        var json = _json.Serialize(message).Value;

        // Assert
        using var document = JsonDocument.Parse(json);
        string[] expected = ["schemaVersion", "delivery", "tenant", "type", "contentVersion", "flags", "traceParent", "event"];
        Assert.Equal(expected, document.RootElement.EnumerateObject().Select(static p => p.Name));
    }

    [Fact]
    public void Serialize_OutgoingMessage_WritesEnumValuesAsStrings()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(flags: MessageFlags.Test);

        // Act
        var json = _json.Serialize(message).Value;

        // Assert
        var root = JsonNode.Parse(json)!;
        Assert.Equal(
            ["Pending", "User", "Test"],
            [root["delivery"]!["status"]!.GetValue<string>(), root["target"]!["kind"]!.GetValue<string>(),
                root["flags"]!.GetValue<string>()]);
    }

    [Fact]
    public void Serialize_OutgoingMessageWithATrace_WritesTheDiscriminatorAsTheFirstTraceProperty()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(trace: new TestTrace("TestRouter"));

        // Act
        var json = _json.Serialize(message).Value;

        // Assert
        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            ["$type=Trace:Test@1", "reason=TestRouter"],
            document.RootElement.GetProperty("trace").EnumerateObject().Select(static p => $"{p.Name}={p.Value.GetString()}"));
    }

    [Fact]
    public void DeserializeOutgoing_MessageWithNoTrace_HasNoTrace()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(trace: null);
        var json = _json.Serialize(message).Value;

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Null(read.Value.Trace);
        Assert.Equal(message, read.Value);
    }

    [Theory]
    [MemberData(nameof(UnknownDiscriminatorRows))]
    public void DeserializeOutgoing_UnknownDiscriminator_ReturnsSerializationFailed(string path, string value)
    {
        // Arrange
        var json = WithValue(_json.Serialize(TestMessages.AnOutgoingMessage(trace: new TestTrace("x"))).Value, path, value);

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(UnknownToThisCodeRows))]
    public void DeserializeOutgoing_ContentTypeOrEnumValueUnknownToThisCode_ReturnsUnsupportedVersion_A8(string path, string value)
    {
        // Arrange
        var json = WithValue(_json.Serialize(TestMessages.AnOutgoingMessage(trace: new TestTrace("x"))).Value, path, value);

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, read.Failure?.Type);
    }

    [Theory]
    [InlineData("a try of an earlier version with no response", "", null)]
    [InlineData("a try with no response", ",\"providerResponse\":null", null)]
    [InlineData("a try with a response", ",\"providerResponse\":\"2.0.0 Ok: queued as 4FQX2\"", "2.0.0 Ok: queued as 4FQX2")]
    public void DeserializeTries_ProviderResponse_ReadsTheResponseOrNull_D409(string row, string providerResponse, string? expected)
    {
        // Arrange
        var json = Encoding.UTF8.GetBytes(
            "[{\"tryNumber\":1,\"startedAtUtc\":\"2030-01-01T00:00:00Z\",\"finishedAtUtc\":\"2030-01-01T00:00:01Z\",\"outcome\":\"Succeeded\"," +
            $"\"providerMessageId\":\"4FQX2\"{providerResponse},\"errorCode\":null,\"errorName\":null,\"errorMessage\":null}}]");

        // Act
        var tries = MsgHatchJson.DeserializeTries(Guid.NewGuid(), json);

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(tries.Value).ProviderResponse));
    }

    [Fact]
    public void DeserializeTries_OutcomeUnknownToThisCode_ReturnsUnsupportedVersion_A8()
    {
        // Arrange
        var json = """
            [{"tryNumber":1,"startedAtUtc":"2030-01-01T00:00:00Z","finishedAtUtc":"2030-01-01T00:00:01Z","outcome":"Bounced","providerMessageId":null,"errorCode":null,"errorName":null,"errorMessage":null}]
            """u8;

        // Act
        var tries = MsgHatchJson.DeserializeTries(Guid.NewGuid(), json);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, tries.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(UnreadableValueRows))]
    public void DeserializeOutgoing_ValueThatTheCodeCannotRead_ReturnsSerializationFailed(string path, string jsonValue)
    {
        // Arrange
        var json = WithValue(_json.Serialize(TestMessages.AnOutgoingMessage(trace: new TestTrace("x"))).Value, path, JsonNode.Parse(jsonValue));

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
    }

    [Fact]
    public void Serialize_ReceivedMessageOfAnUnregisteredMessageType_ReturnsSerializationFailed()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("x")) with { Type = new MessageType("Unregistered") }; // no content type of this name

        // Act
        var result = _json.Serialize(message);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public void Serialize_OutgoingMessageOfAnUnregisteredContentType_ReturnsSerializationFailed()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage() with { ContentType = "Test:Unknown" }; // no content type of this name

        // Act
        var result = _json.Serialize(message);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public void Serialize_OutgoingMessageWhoseEnvelopeDerivesFromTheRegisteredType_ReturnsSerializationFailed()
    {
        // Arrange
        var registered = new ContentTypeEntry(
            "Test:BaseEnvelope", 1, "Test:BaseEnvelope@1", typeof(OutgoingMessage<BaseTestEnvelope>), TestJsonContext.Default.BaseTestEnvelope);
        var json = new MsgHatchJson(TestContentTypes.ARegistryOf(registered));
        var message = AnOutgoingMessageOf(new DerivedTestEnvelope("text", "extra"), registered.ContentType); // registered for the base type only

        // Act
        var result = json.Serialize(message);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public void Serialize_RegistryEntryWithTheJsonTypeOfAnotherType_ReturnsSerializationFailed()
    {
        // Arrange
        var json = new MsgHatchJson(TestContentTypes.ARegistryOf(
            TestContentTypes.TestEventV2 with { ContentJsonTypeInfo = TestJsonContext.Default.OtherTestEvent })); // not the JSON type of TestEvent
        var message = TestMessages.AReceivedMessage(new TestEvent("x"));

        // Act
        var result = json.Serialize(message);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public void DeserializeReceived_RegistryEntryOfThePlainConstructorWithNoShape_ReturnsSerializationFailed()
    {
        // Arrange
        var utf8Json = _json.Serialize(TestMessages.AReceivedMessage(new TestEvent("x"))).Value;
        var json = new MsgHatchJson(TestContentTypes.ARegistryOf(
            new ContentTypeEntry("TestEvent", 2, "TestEvent@2", typeof(ReceivedMessage<TestEvent>), TestJsonContext.Default.TestEvent)));

        // Act
        var read = json.DeserializeReceived(utf8Json);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
    }

    [Fact]
    public void DeserializeReceived_TextThatIsNotJson_ReturnsSerializationFailed()
    {
        // Arrange
        var json = "{ not json"u8.ToArray();

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
    }

    [Fact]
    public void DeserializeReceived_EventThatIsNotJsonWithAMarker_GivesTheTypeAndThePositionAndNoMarker_D498()
    {
        // Arrange
        const string marker = "marker-7f3a";
        var stored = _json.Serialize(TestMessages.AReceivedMessage(new TestEvent("x"))).Value;
        var json = WithRawValue(stored, "event", $"n{marker}"); // the event is no JSON literal

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        var message = Assert.IsType<string>(read.Failure?.Message);
        Assert.Equal(
            (FailureTypes.SerializationFailed, true, false),
            (read.Failure?.Type, Regex.IsMatch(message, @"^JsonReaderException \(line 0, byte \d+\)$"), message.Contains(marker, StringComparison.Ordinal)));
    }

    [Fact]
    public void DeserializeReceived_EventOfJsonNull_GivesOnlyTheTypeNameAsTheMessage_D498()
    {
        // Arrange
        var stored = _json.Serialize(TestMessages.AReceivedMessage(new TestEvent("x"))).Value;
        var json = WithValue(stored, "event", null); // the library throws its JsonException with no position

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal((FailureTypes.SerializationFailed, "JsonException"), (read.Failure?.Type, read.Failure?.Message));
    }

    [Fact]
    public void DeserializeReceived_EventOfAWrongJsonType_GivesOnlyTheTypeNameAsTheMessage_D529()
    {
        // Arrange
        var stored = _json.Serialize(TestMessages.AReceivedMessage(new TestEvent("x"))).Value;
        var json = WithValue(stored, "event", "marker-7f3a"); // the event is a JSON string, so the read of this parsed part fails at a position in the part

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal((FailureTypes.SerializationFailed, "JsonException"), (read.Failure?.Type, read.Failure?.Message));
    }

    [Fact]
    public void DeserializeOutgoing_TraceMemberOfAWrongJsonType_GivesOnlyTheTypeNameAsTheMessage_D529()
    {
        // Arrange
        var stored = _json.Serialize(TestMessages.AnOutgoingMessage(trace: new TestTrace("TestRouter"))).Value;
        var json = WithValue(stored, "trace.reason", 5); // the reason is a number, so the read of the parsed trace fails at a position in the trace

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal((FailureTypes.SerializationFailed, "JsonException"), (read.Failure?.Type, read.Failure?.Message));
    }

    [Fact]
    public void Serialize_UnregisteredTraceType_ReturnsSerializationFailed()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(trace: new UnregisteredTrace());

        // Act
        var result = _json.Serialize(message);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public void DeserializeReceived_OldContentVersion_GivesTheOldClosedType()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEventV1("old"), contentVersion: 1);
        var json = _json.Serialize(message).Value;

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.IsType<ReceivedMessage<TestEventV1>>(read.Value);
        Assert.Equal(message, read.Value);
    }

    [Theory]
    [MemberData(nameof(NewerReceivedVersionRows))]
    public void DeserializeReceived_NewerVersion_ReturnsUnsupportedVersion(string path, int version)
    {
        // Arrange
        var json = WithValue(_json.Serialize(TestMessages.AReceivedMessage(new TestEvent("x"))).Value, path, version);

        // Act
        var read = _json.DeserializeReceived(json);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, read.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(NewerOutgoingVersionRows))]
    public void DeserializeOutgoing_NewerVersion_ReturnsUnsupportedVersion(string path, int version)
    {
        // Arrange
        var json = WithValue(_json.Serialize(TestMessages.AnOutgoingMessage()).Value, path, version);

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, read.Failure?.Type);
    }

    [Fact]
    public void DeserializeOutgoing_TextThatIsNotJson_ReturnsSerializationFailed()
    {
        // Arrange
        var json = "{ not json"u8.ToArray();

        // Act
        var read = _json.DeserializeOutgoing(json);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
    }

    [Fact]
    public void DeserializeReceived_GoldenSampleOfVersion1_GivesTheSampleMessage()
    {
        // Arrange
        var sample = ReadSample("ReceivedMessage.v1.json");
        var expected = new ReceivedMessage<TestEvent>(
            1,
            new DeliveryState
            {
                Id = Guid.Parse("0b6c1f7e-2a44-4d8e-9a3b-61c0f5e2d7a9"),
                Status = DeliveryStatus.Pending,
                TryCount = 0,
                MaxTryCount = 8,
                CreatedAtUtc = TestMessages.CreatedAtUtc,
                LastTryAtUtc = null,
                NextTryAtUtc = TestMessages.CreatedAtUtc,
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = null,
            },
            new TenantId("t1"), new MessageType("TestEvent"), 2, MessageFlags.Test,
            "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", new TestEvent("Order 1001"));

        // Act
        var read = _json.DeserializeReceived(sample);

        // Assert
        Assert.Equal(expected, read.Value);
    }

    [Fact]
    public void DeserializeOutgoing_GoldenSampleOfVersion1WithATrace_GivesTheSampleMessage()
    {
        // Arrange
        var sample = ReadSample("OutgoingMessage.v1.json");
        var expected = new OutgoingMessage<TestEnvelope>(
            1,
            new DeliveryState
            {
                Id = Guid.Parse("7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31"),
                Status = DeliveryStatus.Pending,
                TryCount = 1,
                MaxTryCount = 8,
                CreatedAtUtc = TestMessages.CreatedAtUtc,
                LastTryAtUtc = TestMessages.CreatedAtUtc.AddSeconds(1),
                NextTryAtUtc = TestMessages.CreatedAtUtc.AddSeconds(6),
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = "RateLimited: Maximum sending rate exceeded.",
            },
            Guid.Parse("0b6c1f7e-2a44-4d8e-9a3b-61c0f5e2d7a9"), null, new MessageType("TestEvent"), new ChannelId("Test"),
            new DeliveryTarget(DeliveryTargetKind.User, "1"), "Test:TestEnvelope", 1, MessageFlags.None,
            "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", new TestTrace("TestRouter"),
            new TestEnvelope("Order 1001 is shipped"));

        // Act
        var read = _json.DeserializeOutgoing(sample);

        // Assert
        Assert.Equal(expected, read.Value);
    }

    private static DeliveryState AFullDeliveryState() =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = DeliveryStatus.Failed,
            TryCount = 2,
            MaxTryCount = 3,
            CreatedAtUtc = TestMessages.CreatedAtUtc,
            LastTryAtUtc = TestMessages.CreatedAtUtc.AddSeconds(2),
            NextTryAtUtc = TestMessages.CreatedAtUtc.AddSeconds(7),
            LeaseUntilUtc = TestMessages.CreatedAtUtc.AddSeconds(60),
            ExpiresAtUtc = TestMessages.CreatedAtUtc.AddDays(1),
            LastError = _specialText,
            ClaimCount = 4,
        };

    private static byte[] WithNoDeliveryMember(byte[] json, string member)
    {
        var root = JsonNode.Parse(json)!;
        root["delivery"]!.AsObject().Remove(member);
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    private static OutgoingMessage<TEnvelope> AnOutgoingMessageOf<TEnvelope>(TEnvelope envelope, string contentType)
        where TEnvelope : class =>
        new(
            SchemaVersion: 1, TestMessages.ADeliveryState(), SourceMessageId: Guid.NewGuid(), Tenant: null,
            new MessageType("TestEvent"), new ChannelId("Test"), new DeliveryTarget(DeliveryTargetKind.User, "u1"),
            contentType, ContentVersion: 1, MessageFlags.None, TraceParent: null, Trace: null, envelope);

    private static byte[] WithValue(byte[] json, string path, JsonNode? value)
    {
        var root = JsonNode.Parse(json)!;
        var names = path.Split('.');
        var parent = names[..^1].Aggregate(root, static (node, name) => node[name]!);
        parent[names[^1]] = value;
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    /// <summary>Replaces the value of a top-level property with a raw text, which can be no JSON.</summary>
    private static byte[] WithRawValue(byte[] json, string name, string raw)
    {
        const string placeholder = "raw-value-placeholder";
        var text = Encoding.UTF8.GetString(WithValue(json, name, placeholder));
        return Encoding.UTF8.GetBytes(text.Replace($"\"{placeholder}\"", raw, StringComparison.Ordinal));
    }

    private static byte[] ReadSample(string fileName)
    {
        using var stream = typeof(MsgHatchJsonUnitTests).Assembly
            .GetManifestResourceStream($"MsgHatch.Tests.Unit.Samples.{fileName}")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed record UnregisteredTrace : RouteTrace;
}
