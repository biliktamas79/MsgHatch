using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>Each object type of a request context refuses an unknown member, and each object type of a response context reads it (D477, D549).</summary>
public sealed partial class EndpointJsonUnitTests
{
    public static TheoryData<string, string> RequestWithAnUnknownMemberRows { get; } = new()
    {
        { "PauseRequest", """{"note":"n","unknown":1}""" },
        { "PurgeRequest", """{"finishedBeforeUtc":"2030-01-01T00:00:00Z","maxCount":10,"unknown":1}""" },
        { "InboxFilterRequest", """{"includeTest":true,"unknown":1}""" },
        { "OutboxFilterRequest", """{"includeTest":true,"unknown":1}""" },
        { "ChannelEntryRequest", """{"enabled":true,"revision":0,"unknown":1}""" },
        { "MessageTypeEntryRequest", """{"enabled":true,"revision":0,"unknown":1}""" },
        { "TenantEntryRequest", """{"revision":0,"unknown":1}""" },
    };

    [Theory]
    [MemberData(nameof(RequestWithAnUnknownMemberRows))]
    public void Deserialize_RequestWithAnUnknownMember_Throws_D477(string record, string json)
    {
        // Act
        var exception = Record.Exception(() => Read(record, json)); // the record has no member unknown

        // Assert
        Assert.Equal((record, typeof(JsonException)), (record, exception?.GetType()));
    }

    [Fact]
    public void DeliveryRequestJson_EachObjectTypeOfABody_RefusesAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(DeliveryRequestJson.Default);

        // Assert
        Assert.Equal(
            [
                "InboxFilterRequest refuses an unknown member", "OutboxFilterRequest refuses an unknown member", "PauseRequest refuses an unknown member",
                "PurgeRequest refuses an unknown member",
            ],
            types);
    }

    [Fact]
    public void DeliveryResponseJson_EachObjectTypeOfABody_ReadsAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(DeliveryResponseJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelDownResponse reads an unknown member", "ChannelStatusResponse reads an unknown member", "DeletedMessagesResponse reads an unknown member",
                "DeliveryActionResponse reads an unknown member", "DeliveryStateBody reads an unknown member", "DeliveryTargetBody reads an unknown member",
                "MessageCountResponse reads an unknown member", "MessagePageResponse<OutgoingMessageSummaryResponse> reads an unknown member",
                "MessagePageResponse<ReceivedMessageSummaryResponse> reads an unknown member", "OutgoingMessageDetailResponse reads an unknown member",
                "OutgoingMessageSummaryResponse reads an unknown member", "PublishTryBody reads an unknown member",
                "ReceivedMessageSummaryResponse reads an unknown member", "TrafficReportResponse reads an unknown member",
            ],
            types);
    }

    [Fact]
    public void RegistryRequestJson_EachObjectTypeOfABody_RefusesAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(RegistryRequestJson.Default);

        // Assert
        Assert.Equal(["ChannelEntryRequest refuses an unknown member", "MessageTypeEntryRequest refuses an unknown member"], types);
    }

    [Fact]
    public void RegistryResponseJson_EachObjectTypeOfABody_ReadsAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(RegistryResponseJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelCheckResponse reads an unknown member", "ChannelEntryResponse reads an unknown member", "ChannelStateResponse reads an unknown member",
                "MessageTypeEntryResponse reads an unknown member", "RegistryChannelResponse reads an unknown member", "RegistryMessageTypeResponse reads an unknown member",
            ],
            types);
    }

    [Fact]
    public void TenantRequestJson_EachObjectTypeOfABody_RefusesAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TenantRequestJson.Default);

        // Assert
        Assert.Equal(["TenantEntryRequest refuses an unknown member"], types);
    }

    [Fact]
    public void TenantResponseJson_EachObjectTypeOfABody_ReadsAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TenantResponseJson.Default);

        // Assert
        Assert.Equal(["TenantEntryResponse reads an unknown member", "TenantPageResponse reads an unknown member"], types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "PauseRequest" => JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.PauseRequest),
        "PurgeRequest" => JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.PurgeRequest),
        "InboxFilterRequest" => JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.InboxFilterRequest),
        "OutboxFilterRequest" => JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.OutboxFilterRequest),
        "ChannelEntryRequest" => JsonSerializer.Deserialize(json, RegistryRequestJson.Default.ChannelEntryRequest),
        "MessageTypeEntryRequest" => JsonSerializer.Deserialize(json, RegistryRequestJson.Default.MessageTypeEntryRequest),
        "TenantEntryRequest" => JsonSerializer.Deserialize(json, TenantRequestJson.Default.TenantEntryRequest),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
