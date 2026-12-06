using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The enums of the bodies, which the JSON reads only as their names (H-14, D385).</summary>
public sealed partial class SubscriptionEndpointJsonUnitTests
{
    [Fact]
    public void SubscriptionEndpointJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(SubscriptionEndpointJson.Default);

        // Assert
        Assert.Equal(
            ["ChannelFeatures refuses an integer", "DeliveryTargetKind refuses an integer", "RecipientKind refuses an integer", "RoutingCheckOutcome refuses an integer", "SubscriptionKind refuses an integer", "SubscriptionLevel refuses an integer"],
            enums);
    }

    [Fact]
    public void SubscriptionEndpointJson_NullOfAPropertyThatIsNotNullable_Throws_D385()
    {
        // Arrange
        const string json = """{"items":null,"next":null}"""; // the list of items is not nullable

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, SubscriptionEndpointJson.Default.SubscriptionPageResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }
}
