using MsgHatch.Channels.Email;
using MsgHatch.Domain.Attachments;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The attachments of an email for the delivery queries of the core, which know no email (D617).</summary>
public sealed class EmailMessageUnitTests
{
    [Fact]
    public void Attachments_EmailAsAnAttachmentEnvelope_AreTheAttachmentsOfTheEmailInTheirOrder()
    {
        // Arrange
        EmailAttachment[] files =
        [
            new() { FileName = "terms.pdf", ContentType = "application/pdf", Length = 8, Key = "static/shared/en.terms.pdf/1" },
            new() { FileName = "számla 2030.pdf", ContentType = "application/pdf", Length = 9, Key = "2030-01-01/no-tenant/0a1b" },
        ];
        var email = TestMessages.AnEmail() with { Attachments = files };

        // Act
        var attachments = ((IAttachmentEnvelope)email).Attachments;

        // Assert
        Assert.Equal(files, attachments);
    }

    [Fact]
    public void Attachments_EmailWithNoAttachmentAsAnAttachmentEnvelope_IsNull()
    {
        // Act
        var attachments = ((IAttachmentEnvelope)TestMessages.AnEmail()).Attachments;

        // Assert
        Assert.Null(attachments);
    }

    [Fact]
    public void Equals_TwoEmailsWithEqualAttachmentsInOtherLists_AreEqual()
    {
        // Arrange
        static EmailAttachment File() => new() { FileName = "terms.pdf", ContentType = "application/pdf", Length = 8, Key = "a" };
        var first = TestMessages.AnEmail() with { Attachments = [File()] };
        var second = TestMessages.AnEmail() with { Attachments = [File()] };

        // Act
        var equal = first.Equals(second);

        // Assert
        Assert.True(equal);
    }
}
