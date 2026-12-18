using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "message", new EmailMessage
        {
            To = [TestAddresses.An("user@acme.example")],
            Subject = "Subject",
            HtmlBody = "<p>Body</p>",
            Cc = [TestAddresses.An("copy@acme.example")],
        }, new EmailMessage
        {
            To = [TestAddresses.An("user@acme.example")],
            Subject = "Subject",
            HtmlBody = "<p>Body</p>",
            Cc = [TestAddresses.An("copy@acme.example")],
        } },
        { "message with attachments", new EmailMessage
        {
            To = [TestAddresses.An("user@acme.example")],
            Subject = "Subject",
            HtmlBody = "<p>Body</p>",
            Attachments = [new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 5, Key = "key" }],
        }, new EmailMessage
        {
            To = [TestAddresses.An("user@acme.example")],
            Subject = "Subject",
            HtmlBody = "<p>Body</p>",
            Attachments = [new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 5, Key = "key" }],
        } },
        { "settings", new EmailChannelSettings(To: [TestAddresses.An("user@acme.example")], ReplyTo: [TestAddresses.An("reply@acme.example")]), new EmailChannelSettings(To: [TestAddresses.An("user@acme.example")], ReplyTo: [TestAddresses.An("reply@acme.example")]) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Channels.Email";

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
