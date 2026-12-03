using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "cache entry", new HybridCacheSubscriptionEntry([TestSubscriptions.A(_id)]), new HybridCacheSubscriptionEntry([TestSubscriptions.A(_id)]) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions.Caching.Hybrid";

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
