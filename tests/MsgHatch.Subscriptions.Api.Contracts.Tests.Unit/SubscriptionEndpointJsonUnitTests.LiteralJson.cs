using System.Text.Json;
using MsgHatch.Subscriptions.Api.Contracts.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The literal JSON of each request, response, and body record of the package (D549).</summary>
public sealed partial class SubscriptionEndpointJsonUnitTests
{
    [Fact]
    public void Serialize_SubscriptionRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionRequest();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionRequestJson.Default.SubscriptionRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfSubscriptionRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionRequestJson.Default.SubscriptionRequest);

        // Assert
        Assert.Equal(Comparable(record), Comparable(read!));

        static object Comparable(SubscriptionRequest value) => (value with { Settings = null }, value.Settings?.GetRawText());
    }

    [Fact]
    public void Serialize_RoutingVerificationBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingVerificationBody();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionRequestJson.Default.RoutingVerificationBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfRoutingVerificationBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingVerificationBody();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionRequestJson.Default.RoutingVerificationBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_SubscriptionRecipientsBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionRecipientsBody();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionRequestJson.Default.SubscriptionRecipientsBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfSubscriptionRecipientsBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionRecipientsBody();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionRequestJson.Default.SubscriptionRecipientsBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_SubscriptionResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.SubscriptionResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfSubscriptionResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.SubscriptionResponse);

        // Assert
        Assert.Equal(Comparable(record), Comparable(read!));

        static object Comparable(SubscriptionResponse value) => (value with { Settings = null }, value.Settings?.GetRawText());
    }

    [Fact]
    public void Serialize_SubscriptionPageResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionPageResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.SubscriptionPageResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfSubscriptionPageResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionPageResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.SubscriptionPageResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_SubscriptionCountResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionCountResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.SubscriptionCountResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfSubscriptionCountResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.SubscriptionCountResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.SubscriptionCountResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_MessageTypeResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.MessageTypeResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfMessageTypeResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.MessageTypeResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.ChannelResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.ChannelResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_RoutingVerificationResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingVerificationResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.RoutingVerificationResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfRoutingVerificationResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingVerificationResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.RoutingVerificationResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_RoutingCheckResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingCheckResponse();

        // Act
        var written = JsonSerializer.Serialize(record, SubscriptionResponseJson.Default.RoutingCheckResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfRoutingCheckResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.RoutingCheckResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, SubscriptionResponseJson.Default.RoutingCheckResponse);

        // Assert
        Assert.Equal(record, read);
    }
}
