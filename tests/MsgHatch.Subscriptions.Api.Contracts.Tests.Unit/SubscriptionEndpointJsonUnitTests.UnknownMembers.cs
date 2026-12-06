using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>
/// Each request body refuses an unknown member, and each response body reads it (D477). The recipients body is also a part
/// of a response, so it stays tolerant.
/// </summary>
public sealed partial class SubscriptionEndpointJsonUnitTests
{
    public static TheoryData<string, string> RequestWithAnUnknownMemberRows { get; } = new()
    {
        { "SubscriptionRequest", """{"messageType":"A","kind":"OptOut","unknown":1}""" },
        { "RoutingVerificationBody", """{"testUsers":["1"],"languages":["en"],"unknown":1}""" },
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
    public void SubscriptionEndpointJson_EachObjectTypeOfABody_RefusesAnUnknownMemberOnlyAsARequest_D477()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(SubscriptionEndpointJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelResponse reads an unknown member", "MessageTypeResponse reads an unknown member", "RoutingCheckResponse reads an unknown member",
                "RoutingVerificationBody refuses an unknown member", "RoutingVerificationResponse reads an unknown member",
                "SubscriptionCountResponse reads an unknown member", "SubscriptionPageResponse reads an unknown member",
                "SubscriptionRecipientsBody reads an unknown member", "SubscriptionRequest refuses an unknown member", "SubscriptionResponse reads an unknown member",
            ],
            types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "SubscriptionRequest" => JsonSerializer.Deserialize(json, SubscriptionEndpointJson.Default.SubscriptionRequest),
        "RoutingVerificationBody" => JsonSerializer.Deserialize(json, SubscriptionEndpointJson.Default.RoutingVerificationBody),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
