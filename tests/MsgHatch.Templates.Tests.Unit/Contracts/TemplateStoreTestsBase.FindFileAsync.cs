using System.Text;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Tests.Unit.Contracts;

public abstract partial class TemplateStoreTestsBase<TStore>
{
    [Theory]
    [MemberData(nameof(TemplateStoreTestRows.FileRows), MemberType = typeof(TemplateStoreTestRows))]
    public async Task FindFileAsync_ExistingFile_GivesTheBytesOfItsFile(string row, string language, string? scope, string expectedContent)
    {
        // Act
        var result = await Store.FindFileAsync(AFileLookup(language, scope), Ct);

        // Assert
        Assert.Equal((row, expectedContent), (row, result.Value is { } file ? Encoding.Latin1.GetString(file.Content.Span) : null));
    }

    [Theory]
    [MemberData(nameof(TemplateStoreTestRows.NoFileRows), MemberType = typeof(TemplateStoreTestRows))]
    public async Task FindFileAsync_NoFileOfTheLookup_GivesNullAndNoError(string row, string language, string? scope, string name)
    {
        // Act
        var result = await Store.FindFileAsync(AFileLookup(language, scope, name), Ct);

        // Assert
        Assert.Equal((row, false, (TemplateFile?)null), (row, result.IsFailure, result.Value));
    }

    protected static TemplateLookup AFileLookup(string language = "en", string? scope = null, string name = "terms.pdf") =>
        new(TemplateAttachments.Type, language, scope, name, TemplatePartKind.File);
}
