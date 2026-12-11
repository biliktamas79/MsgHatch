using System.Text.Json;
using MsgHatch.Subscriptions.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>
/// The response context is tolerant (D549): an unknown member is left out, and an unknown name of an enum gives -1. An
/// integer for an enum stays invalid JSON.
/// </summary>
public sealed partial class SubscriptionEndpointJsonUnitTests
{
    public static TheoryData<string> IntegerForAnEnumRows => ["SubscriptionKind", "nullable SubscriptionLevel"];

    [Fact]
    public void DeserializeResponse_UnknownMember_IgnoresIt()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionCountResponse();
        var withAnUnknownMember = json.Insert(1, "\"unknown\":{\"list\":[1]},"); // the record has no member unknown

        // Act
        var read = JsonSerializer.Deserialize(withAnUnknownMember, SubscriptionResponseJson.Default.SubscriptionCountResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void DeserializeResponse_UnknownNameOfAnEnum_GivesTheValueMinus1()
    {
        // Arrange
        var json = ContractSamples.SubscriptionResponse().Json.Replace("\"kind\":\"Channel\"", "\"kind\":\"Digest\"", StringComparison.Ordinal); // SubscriptionKind has no Digest

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.SubscriptionResponse);

        // Assert
        Assert.Equal((SubscriptionKind)(-1), read!.Kind);
    }

    [Theory]
    [MemberData(nameof(IntegerForAnEnumRows))]
    public void DeserializeResponse_IntegerForAnEnum_GivesAJsonException(string row)
    {
        // Act
        var exception = Record.Exception(() => ReadWithAnInteger(row));

        // Assert
        Assert.Equal((row, typeof(JsonException)), (row, exception?.GetType()));
    }

    [Fact]
    public void ContractEnums_EachEnumOfAContract_HasNoValueMinus1()
    {
        // Act
        var enums = ContractBodyTypes.ValueMinus1Of(SubscriptionRequestJson.Default, SubscriptionResponseJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelFeatures has no value -1", "DeliveryTargetKind has no value -1", "RecipientKind has no value -1", "RoutingCheckOutcome has no value -1",
                "SubscriptionKind has no value -1", "SubscriptionLevel has no value -1",
            ],
            enums);
    }

    private static object? ReadWithAnInteger(string row) => row switch
    {
        "SubscriptionKind" => JsonSerializer.Deserialize(
            ContractSamples.SubscriptionResponse().Json.Replace("\"kind\":\"Channel\"", "\"kind\":0", StringComparison.Ordinal),
            SubscriptionResponseJson.Default.SubscriptionResponse),
        "nullable SubscriptionLevel" => JsonSerializer.Deserialize(
            ContractSamples.RoutingCheckResponse().Json.Replace("\"level\":\"User\"", "\"level\":2", StringComparison.Ordinal),
            SubscriptionResponseJson.Default.RoutingCheckResponse),
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The test has no enum with this name."),
    };
}
