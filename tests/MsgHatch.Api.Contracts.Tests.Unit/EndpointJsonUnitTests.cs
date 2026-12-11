using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The enums of the bodies, which the JSON reads only as their names (H-14, D385, D549).</summary>
public sealed partial class EndpointJsonUnitTests
{
    [Fact]
    public void DeliveryRequestJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(DeliveryRequestJson.Default);

        // Assert
        Assert.Equal(["DeliveryStatus refuses an integer", "DeliveryTargetKind refuses an integer"], enums);
    }

    [Fact]
    public void DeliveryResponseJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(DeliveryResponseJson.Default);

        // Assert
        Assert.Equal(
            ["ChannelDownReason refuses an integer", "ChannelFeatures refuses an integer", "DeliveryStatus refuses an integer", "DeliveryTargetKind refuses an integer", "MessageFlags refuses an integer", "PublishOutcome refuses an integer"],
            enums);
    }

    [Fact]
    public void RegistryResponseJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(RegistryResponseJson.Default);

        // Assert
        Assert.Equal(
            ["ChannelDownReason refuses an integer", "ChannelFeatures refuses an integer", "ChannelStateKind refuses an integer"],
            enums);
    }

    [Fact]
    public void DeliveryResponseJson_NullOfAPropertyThatIsNotNullable_Throws_D385()
    {
        // Arrange
        const string json = """{"inbox":null,"outbox":[]}"""; // the inbox is not nullable

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.TrafficReportResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }

    [Fact]
    public void RegistryResponseJson_NullOfAPropertyThatIsNotNullable_Throws_D385()
    {
        // Arrange
        const string json = """{"channel":null,"errorCode":null,"errorName":null,"changed":false}"""; // the channel is not nullable

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, RegistryResponseJson.Default.ChannelCheckResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }
}
