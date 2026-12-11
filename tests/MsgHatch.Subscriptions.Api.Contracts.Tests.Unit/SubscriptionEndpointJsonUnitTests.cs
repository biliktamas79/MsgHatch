using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The enums of the bodies, which the JSON reads only as their names (H-14, D385, D549).</summary>
public sealed partial class SubscriptionEndpointJsonUnitTests
{
    [Fact]
    public void SubscriptionRequestJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(SubscriptionRequestJson.Default);

        // Assert
        Assert.Equal(["RecipientKind refuses an integer", "SubscriptionKind refuses an integer", "SubscriptionLevel refuses an integer"], enums);
    }

    [Fact]
    public void SubscriptionResponseJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(SubscriptionResponseJson.Default);

        // Assert
        Assert.Equal(
            ["ChannelFeatures refuses an integer", "DeliveryTargetKind refuses an integer", "RecipientKind refuses an integer", "RoutingCheckOutcome refuses an integer", "SubscriptionKind refuses an integer", "SubscriptionLevel refuses an integer"],
            enums);
    }

    [Fact]
    public void SubscriptionResponseJson_NullOfAPropertyThatIsNotNullable_Throws_D385()
    {
        // Arrange
        const string json = """{"items":null,"next":null}"""; // the list of items is not nullable

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.SubscriptionPageResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }
}
