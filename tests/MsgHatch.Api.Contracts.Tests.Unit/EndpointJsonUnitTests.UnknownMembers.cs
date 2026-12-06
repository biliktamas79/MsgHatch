using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>Each request body refuses an unknown member, and each response body reads it (D477).</summary>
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
    public void DeliveryEndpointJson_EachObjectTypeOfABody_RefusesAnUnknownMemberOnlyAsARequest_D477()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(DeliveryEndpointJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelDownResponse reads an unknown member", "ChannelStatusResponse reads an unknown member", "DeletedMessages reads an unknown member",
                "DeliveryActionResult reads an unknown member", "DeliveryState reads an unknown member", "DeliveryTarget reads an unknown member",
                "InboxFilterRequest refuses an unknown member", "MessageCountResponse reads an unknown member",
                "MessagePageResponse<OutgoingMessageSummaryResponse> reads an unknown member", "MessagePageResponse<ReceivedMessageSummaryResponse> reads an unknown member",
                "OutboxFilterRequest refuses an unknown member", "OutgoingMessageDetailResponse reads an unknown member",
                "OutgoingMessageSummaryResponse reads an unknown member", "PauseRequest refuses an unknown member", "PublishTry reads an unknown member",
                "PurgeRequest refuses an unknown member", "ReceivedMessageSummaryResponse reads an unknown member", "TrafficReportResponse reads an unknown member",
            ],
            types);
    }

    [Fact]
    public void RegistryEndpointJson_EachObjectTypeOfABody_RefusesAnUnknownMemberOnlyAsARequest_D477()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(RegistryEndpointJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelCheckResponse reads an unknown member", "ChannelEntryRequest refuses an unknown member", "ChannelEntryResponse reads an unknown member",
                "ChannelStateResponse reads an unknown member", "MessageTypeEntryRequest refuses an unknown member", "MessageTypeEntryResponse reads an unknown member",
                "RegistryChannelResponse reads an unknown member", "RegistryMessageTypeResponse reads an unknown member",
            ],
            types);
    }

    [Fact]
    public void TenantEndpointJson_EachObjectTypeOfABody_RefusesAnUnknownMemberOnlyAsARequest_D477()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TenantEndpointJson.Default);

        // Assert
        Assert.Equal(
            ["TenantEntryRequest refuses an unknown member", "TenantEntryResponse reads an unknown member", "TenantPageResponse reads an unknown member"],
            types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "PauseRequest" => JsonSerializer.Deserialize(json, DeliveryEndpointJson.Default.PauseRequest),
        "PurgeRequest" => JsonSerializer.Deserialize(json, DeliveryEndpointJson.Default.PurgeRequest),
        "InboxFilterRequest" => JsonSerializer.Deserialize(json, DeliveryEndpointJson.Default.InboxFilterRequest),
        "OutboxFilterRequest" => JsonSerializer.Deserialize(json, DeliveryEndpointJson.Default.OutboxFilterRequest),
        "ChannelEntryRequest" => JsonSerializer.Deserialize(json, RegistryEndpointJson.Default.ChannelEntryRequest),
        "MessageTypeEntryRequest" => JsonSerializer.Deserialize(json, RegistryEndpointJson.Default.MessageTypeEntryRequest),
        "TenantEntryRequest" => JsonSerializer.Deserialize(json, TenantEndpointJson.Default.TenantEntryRequest),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
