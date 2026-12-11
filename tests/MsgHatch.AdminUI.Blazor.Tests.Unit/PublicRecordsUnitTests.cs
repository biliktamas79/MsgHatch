using MsgHatch.Tests.Shared;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "outgoing row", new TrafficOutgoingRow("A", "Email", false, new Dictionary<string, double> { ["0"] = 1.5 }), new TrafficOutgoingRow("A", "Email", false, new Dictionary<string, double> { ["0"] = 1.5 }) },
        { "bar", new TrafficBar(0, 1, 0, 1, 0, 1, 0, ["A: 1"]), new TrafficBar(0, 1, 0, 1, 0, 1, 0, ["A: 1"]) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.AdminUI.Blazor";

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
