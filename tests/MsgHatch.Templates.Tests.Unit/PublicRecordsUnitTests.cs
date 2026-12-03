using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "part info", new TemplatePartInfo(new MessageType("A"), new TemplatePart("Body", TemplatePartKind.Html), ["liquid"], false), new TemplatePartInfo(new MessageType("A"), new TemplatePart("Body", TemplatePartKind.Html), ["liquid"], false) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Templates";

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
