using MsgHatch.Subscriptions;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "verification body", new RoutingVerificationBody(["1"], ["en"]), new RoutingVerificationBody(["1"], ["en"]) },
        { "recipients body", new SubscriptionRecipientsBody(RecipientKind.NamedUsers, ["1", "2"]), new SubscriptionRecipientsBody(RecipientKind.NamedUsers, ["1", "2"]) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions.Api.Contracts";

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
