using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions.Caching.FusionCache";

        // Act
        var withReferenceEquality = PublicRecordsCheck.WithReferenceEquality(package);

        // Assert
        Assert.Empty(withReferenceEquality);
    }
}
