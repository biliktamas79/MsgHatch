using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>
/// Each object type of the request context refuses an unknown member, and each object type of the response context reads it
/// (D477, D549). The recipients body is in a request and in a response, so the context of the direction reads it.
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
    public void SubscriptionRequestJson_EachObjectTypeOfABody_RefusesAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(SubscriptionRequestJson.Default);

        // Assert
        Assert.Equal(
            ["RoutingVerificationBody refuses an unknown member", "SubscriptionRecipientsBody refuses an unknown member", "SubscriptionRequest refuses an unknown member"],
            types);
    }

    [Fact]
    public void SubscriptionResponseJson_EachObjectTypeOfABody_ReadsAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(SubscriptionResponseJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelResponse reads an unknown member", "MessageTypeResponse reads an unknown member", "RoutingCheckResponse reads an unknown member",
                "RoutingVerificationResponse reads an unknown member", "SubscriptionCountResponse reads an unknown member", "SubscriptionPageResponse reads an unknown member",
                "SubscriptionRecipientsBody reads an unknown member", "SubscriptionResponse reads an unknown member",
            ],
            types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "SubscriptionRequest" => JsonSerializer.Deserialize(json, SubscriptionRequestJson.Default.SubscriptionRequest),
        "RoutingVerificationBody" => JsonSerializer.Deserialize(json, SubscriptionRequestJson.Default.RoutingVerificationBody),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
