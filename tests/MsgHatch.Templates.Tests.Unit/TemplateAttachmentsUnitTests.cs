using MsgHatch.Templates;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>The name rule of the static files (D613).</summary>
public sealed class TemplateAttachmentsUnitTests
{
    [Theory]
    [InlineData("terms.pdf")]
    [InlineData("terms-2030.pdf")]
    [InlineData("terms_of_use.txt")]
    [InlineData("1.pdf")]
    [InlineData("a.7z")]
    public void IsValidName_NameOfTheRule_GivesTrue(string name)
    {
        // Act
        var valid = TemplateAttachments.IsValidName(name);

        // Assert
        Assert.True(valid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("terms")] // no extension
    [InlineData("terms.")] // an empty extension
    [InlineData(".pdf")] // no name before the dot
    [InlineData("Terms.pdf")] // a capital letter in the name
    [InlineData("terms.PDF")] // a capital letter in the extension
    [InlineData("terms.tar.gz")] // a second dot
    [InlineData("terms.p-f")] // a dash in the extension
    [InlineData("ter ms.pdf")] // a space
    [InlineData("a/b.pdf")] // a path
    [InlineData("árak.pdf")] // an accented letter
    public void IsValidName_NameThatBreaksTheRule_GivesFalse(string? name)
    {
        // Act
        var valid = TemplateAttachments.IsValidName(name);

        // Assert
        Assert.False(valid);
    }

    [Fact]
    public void Type_ReservedMessageType_IsAttachments()
    {
        // Act
        var type = TemplateAttachments.Type;

        // Assert
        Assert.Equal("Attachments", type.Name);
    }
}
