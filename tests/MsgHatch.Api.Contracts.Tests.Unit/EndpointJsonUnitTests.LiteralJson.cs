using System.Text.Json;
using MsgHatch.Api.Contracts.Tests.Unit.TestTypes;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The literal JSON of each request, response, and body record of the package (D549, D550).</summary>
public sealed partial class EndpointJsonUnitTests
{
    [Fact]
    public void Serialize_PauseRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.PauseRequest();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryRequestJson.Default.PauseRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfPauseRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.PauseRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.PauseRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_PurgeRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.PurgeRequest();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryRequestJson.Default.PurgeRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfPurgeRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.PurgeRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.PurgeRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_InboxFilterRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.InboxFilterRequest();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryRequestJson.Default.InboxFilterRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfInboxFilterRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.InboxFilterRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.InboxFilterRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_OutboxFilterRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.OutboxFilterRequest();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryRequestJson.Default.OutboxFilterRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfOutboxFilterRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.OutboxFilterRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryRequestJson.Default.OutboxFilterRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelEntryRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelEntryRequest();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryRequestJson.Default.ChannelEntryRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelEntryRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelEntryRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryRequestJson.Default.ChannelEntryRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_MessageTypeEntryRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeEntryRequest();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryRequestJson.Default.MessageTypeEntryRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfMessageTypeEntryRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeEntryRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryRequestJson.Default.MessageTypeEntryRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TenantEntryRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantEntryRequest();

        // Act
        var written = JsonSerializer.Serialize(record, TenantRequestJson.Default.TenantEntryRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTenantEntryRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantEntryRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, TenantRequestJson.Default.TenantEntryRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelStatusResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelStatusResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.ChannelStatusResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelStatusResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelStatusResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.ChannelStatusResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_MessageCountResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageCountResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.MessageCountResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfMessageCountResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageCountResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.MessageCountResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TrafficReportResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficReportResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.TrafficReportResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTrafficReportResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficReportResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.TrafficReportResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ReceivedMessageSummaryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ReceivedMessageSummaryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.ReceivedMessageSummaryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfReceivedMessageSummaryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ReceivedMessageSummaryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.ReceivedMessageSummaryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_OutgoingMessageSummaryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingMessageSummaryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.OutgoingMessageSummaryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfOutgoingMessageSummaryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingMessageSummaryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.OutgoingMessageSummaryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_MessagePageResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.MessagePageResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.MessagePageResponseReceivedMessageSummaryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfMessagePageResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.MessagePageResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.MessagePageResponseReceivedMessageSummaryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_OutgoingMessageDetailResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingMessageDetailResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.OutgoingMessageDetailResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfOutgoingMessageDetailResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingMessageDetailResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.OutgoingMessageDetailResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_RegistryChannelResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.RegistryChannelResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.RegistryChannelResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfRegistryChannelResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.RegistryChannelResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.RegistryChannelResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelDownResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelDownResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.ChannelDownResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelDownResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelDownResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.ChannelDownResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelStateResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelStateResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.ChannelStateResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelStateResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelStateResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.ChannelStateResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelCheckResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelCheckResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.ChannelCheckResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelCheckResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelCheckResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.ChannelCheckResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_RegistryMessageTypeResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.RegistryMessageTypeResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.RegistryMessageTypeResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfRegistryMessageTypeResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.RegistryMessageTypeResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.RegistryMessageTypeResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ChannelEntryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelEntryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.ChannelEntryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfChannelEntryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ChannelEntryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.ChannelEntryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_MessageTypeEntryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeEntryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, RegistryResponseJson.Default.MessageTypeEntryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfMessageTypeEntryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.MessageTypeEntryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, RegistryResponseJson.Default.MessageTypeEntryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TenantEntryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantEntryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TenantResponseJson.Default.TenantEntryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTenantEntryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantEntryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TenantResponseJson.Default.TenantEntryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TenantPageResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantPageResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TenantResponseJson.Default.TenantPageResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTenantPageResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TenantPageResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TenantResponseJson.Default.TenantPageResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_FailureTypeBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.FailureTypeBody();

        // Act
        var written = JsonSerializer.Serialize(record, ApiErrorJson.Default.FailureTypeBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfFailureTypeBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.FailureTypeBody();

        // Act
        var read = JsonSerializer.Deserialize(json, ApiErrorJson.Default.FailureTypeBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_DeliveryStateBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryStateBody();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.DeliveryStateBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfDeliveryStateBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryStateBody();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.DeliveryStateBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_DeliveryTargetBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryTargetBody();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.DeliveryTargetBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfDeliveryTargetBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryTargetBody();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.DeliveryTargetBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_PublishTryBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.PublishTryBody();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.PublishTryBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfPublishTryBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.PublishTryBody();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.PublishTryBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_DeliveryActionResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryActionResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.DeliveryActionResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfDeliveryActionResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.DeliveryActionResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.DeliveryActionResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_DeletedMessagesResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.DeletedMessagesResponse();

        // Act
        var written = JsonSerializer.Serialize(record, DeliveryResponseJson.Default.DeletedMessagesResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfDeletedMessagesResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.DeletedMessagesResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.DeletedMessagesResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TrafficSecondResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficSecondResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TrafficHubJson.Default.TrafficSecondResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTrafficSecondResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficSecondResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficSecondResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_ReceivedTrafficBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.ReceivedTrafficBody();

        // Act
        var written = JsonSerializer.Serialize(record, TrafficHubJson.Default.ReceivedTrafficBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfReceivedTrafficBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.ReceivedTrafficBody();

        // Act
        var read = JsonSerializer.Deserialize(json, TrafficHubJson.Default.ReceivedTrafficBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_OutgoingTrafficBody_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingTrafficBody();

        // Act
        var written = JsonSerializer.Serialize(record, TrafficHubJson.Default.OutgoingTrafficBody);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfOutgoingTrafficBody_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.OutgoingTrafficBody();

        // Act
        var read = JsonSerializer.Deserialize(json, TrafficHubJson.Default.OutgoingTrafficBody);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TrafficScopeResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficScopeResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TrafficHubJson.Default.TrafficScopeResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTrafficScopeResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TrafficScopeResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficScopeResponse);

        // Assert
        Assert.Equal(record, read);
    }
}
