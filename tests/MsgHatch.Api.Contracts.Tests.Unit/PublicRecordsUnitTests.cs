using MsgHatch.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "message page", new MessagePageResponse<string> { Items = ["a", "b"], Next = null }, new MessagePageResponse<string> { Items = ["a", "b"], Next = null } },
        { "traffic second", ContractSamples.TrafficSecondResponse().Record, ContractSamples.TrafficSecondResponse().Record },
        { "traffic scope", ContractSamples.TrafficScopeResponse().Record, ContractSamples.TrafficScopeResponse().Record },
        { "inbox filter", new InboxFilterRequest(Ids: [_id]), new InboxFilterRequest(Ids: [_id]) },
        { "message type entry", new MessageTypeEntryRequest(true, 1, DisabledChannels: ["Email"]), new MessageTypeEntryRequest(true, 1, DisabledChannels: ["Email"]) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Api.Contracts";

        // Act
        var withReferenceEquality = PublicRecordsCheck.WithReferenceEquality(package);

        // Assert
        Assert.Empty(withReferenceEquality);
    }

    [Theory]
    [MemberData(nameof(EqualRecordRows))]
    public void Equals_SameItemsInOtherCollections_IsTrueWithTheSameHashCode_D388(string row, object first, object second)
    {
        // Act
        var equal = first.Equals(second);

        // Assert
        Assert.Equal((row, true, true), (row, equal, first.GetHashCode() == second.GetHashCode()));
    }
}
