using MsgHatch.Tests.Shared;

namespace MsgHatch.Tests.Unit;

/// <summary>The form of the records of D548: <c>init</c> properties, and no constructor with a parameter.</summary>
public sealed class InitRecordsUnitTests
{
    public static TheoryData<string, string[]> Rows => new()
    {
        { "MsgHatch.Domain.Management.OutboxQuery", ["Ids", "Status", "Type", "Channel", "Target", "SourceMessageId", "CreatedFromUtc", "CreatedToUtc", "DueBeforeUtc", "IncludeTest", "Limit", "After"] },
        { "MsgHatch.Domain.Management.InboxQuery", ["Ids", "Status", "Type", "CreatedFromUtc", "CreatedToUtc", "DueBeforeUtc", "IncludeTest", "Limit", "After"] },
        { "MsgHatch.Domain.Management.TrafficQuery", ["CreatedFromUtc", "CreatedToUtc", "Status", "IncludeTest"] },
        { "MsgHatch.Domain.Management.TenantQuery", ["Limit", "After"] },
        { "MsgHatch.Domain.Delivery.DeliveryState", ["ClaimCount"] },
        { "MsgHatch.Domain.Delivery.PublishTry", ["ProviderResponse"] },
        { "MsgHatch.Domain.Management.OutgoingMessageSummary", [] },
        { "MsgHatch.Domain.Management.ReceivedMessageSummary", [] },
        { "MsgHatch.Domain.Management.MessageCount", [] },
        { "MsgHatch.Domain.Dispatch.ChannelState", [] },
        { "MsgHatch.Domain.Dispatch.ChannelDown", [] },
        { "MsgHatch.Domain.Management.ChannelStatus", [] },
        { "MsgHatch.Domain.Management.RegistryChannel", ["Current", "Entry"] },
        { "MsgHatch.Domain.Management.RegistryMessageType", ["Entry"] },
        { "MsgHatch.Domain.Persistence.TenantEntry", [] },
        { "MsgHatch.Domain.Traffic.TrafficSecond", [] },
        { "MsgHatch.Domain.Traffic.ReceivedTraffic", [] },
        { "MsgHatch.Domain.Traffic.OutgoingTraffic", [] },
        { "MsgHatch.Domain.Traffic.TrafficScope", [] },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void InitRecords_EachRecordOfD548_HasInitPropertiesAndNoConstructorWithParameters(string record, string[] optionalMembers)
    {
        // Arrange
        const string package = "MsgHatch";

        // Act
        var violations = InitRecordsCheck.Violations(package, record, optionalMembers);

        // Assert
        Assert.Empty(violations);
    }
}
