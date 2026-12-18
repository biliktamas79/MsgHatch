using MsgHatch.Templates;

namespace MsgHatch.Templates.Tests.Unit.Contracts;

/// <summary>
/// The use cases of the static files of <see cref="ITemplateWriter"/> (D617). Each test method uses a file of its own, with
/// the name of the method in small letters, because each static file has the message type <see cref="TemplateAttachments.Type"/>.
/// </summary>
public abstract partial class TemplateWriterTestsBase<TStore>
{
    private const string _firstHex = "2550444601";
    private const string _secondHex = "255044460203";
    private static readonly byte[] _firstBytes = Convert.FromHexString(_firstHex);
    private static readonly byte[] _secondBytes = Convert.FromHexString(_secondHex);

    protected string FileName { get; } = TestContext.Current.TestMethod!.MethodName.ToLowerInvariant() + ".pdf";

    [Fact]
    public async Task SaveFileAsync_NewFileWithVersion0_GivesTheEntryOfTheBytesThatFindFileAsyncReads()
    {
        // Act
        var entry = await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);

        // Assert
        var file = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal(
            (AFileLookup(), true, _firstHex, entry.Value.Version),
            (entry.Value.Lookup, entry.Value.Version > 0, HexOf(file.Value), file.Value?.Key.Version));
    }

    [Fact]
    public async Task SaveFileAsync_ExistingFileWithItsVersion_GivesALaterVersionWithTheNewBytes()
    {
        // Arrange
        var first = await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);

        // Act
        var second = await Store.SaveFileAsync(AFileLookup(), _secondBytes, first.Value.Version, Ct);

        // Assert
        var file = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal(
            (true, _secondHex, second.Value.Version),
            (second.Value.Version > first.Value.Version, HexOf(file.Value), file.Value?.Key.Version));
    }

    [Fact]
    public async Task SaveFileAsync_OldVersion_GivesConflictAndKeepsTheBytes()
    {
        // Arrange
        var first = await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);
        await Store.SaveFileAsync(AFileLookup(), _secondBytes, first.Value.Version, Ct);

        // Act
        var result = await Store.SaveFileAsync(AFileLookup(), _firstBytes, first.Value.Version, Ct);

        // Assert
        var file = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal((409, _secondHex), (result.Failure?.Type.Code, HexOf(file.Value)));
    }

    [Fact]
    public async Task SaveFileAsync_Version0OfAnExistingFile_GivesConflictAndKeepsTheBytes()
    {
        // Arrange
        await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);

        // Act
        var result = await Store.SaveFileAsync(AFileLookup(), _secondBytes, 0, Ct);

        // Assert
        var file = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal((409, _firstHex), (result.Failure?.Type.Code, HexOf(file.Value)));
    }

    [Fact]
    public async Task SaveFileAsync_FileOfAScope_IsFoundOnlyWithThatScope()
    {
        // Act
        await Store.SaveFileAsync(AFileLookup(scope: "42"), _firstBytes, 0, Ct);

        // Assert
        var scoped = await Store.FindFileAsync(AFileLookup(scope: "42"), Ct);
        var unscoped = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal((_firstHex, null), (HexOf(scoped.Value), unscoped.Value));
    }

    [Fact]
    public async Task DeleteFileAsync_ExistingFile_RemovesIt()
    {
        // Arrange
        await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);

        // Act
        var error = await Store.DeleteFileAsync(AFileLookup(), Ct);

        // Assert
        var file = await Store.FindFileAsync(AFileLookup(), Ct);
        Assert.Equal((null, null), (error, file.Value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing-company")]
    public async Task DeleteFileAsync_MissingFile_GivesNoError(string? scope)
    {
        // Act
        var error = await Store.DeleteFileAsync(AFileLookup(scope: scope), Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task ListAsync_TypeAttachments_GivesTheFilesOfTheKindFileInTheOrderOfScopeAndLanguage()
    {
        // Arrange
        TemplateEntry[] saved =
        [
            (await Store.SaveFileAsync(AFileLookup("hu-HU", scope: "listed"), _firstBytes, 0, Ct)).Value,
            (await Store.SaveFileAsync(AFileLookup("hu-HU"), _firstBytes, 0, Ct)).Value,
            (await Store.SaveFileAsync(AFileLookup("en"), _firstBytes, 0, Ct)).Value,
        ];

        // Act
        var entries = await Store.ListAsync(new TemplateQuery { Type = TemplateAttachments.Type }, Ct);

        // Assert
        Assert.Equal([saved[2], saved[1], saved[0]], [.. entries.Value.Where(entry => entry.Lookup.Part == FileName)]);
    }

    [Fact]
    public async Task ListAsync_TypeOfATemplate_GivesNoFile()
    {
        // Arrange
        var template = await Store.SaveAsync(ALookup(), "Text", 0, Ct);
        await Store.SaveFileAsync(AFileLookup(), _firstBytes, 0, Ct);

        // Act
        var entries = await Store.ListAsync(new TemplateQuery { Type = Type }, Ct);

        // Assert
        Assert.Equal([template.Value], entries.Value);
    }

    private static string? HexOf(TemplateFile? file) => file is null ? null : Convert.ToHexString(file.Content.Span);

    protected TemplateLookup AFileLookup(string language = "en", string? scope = null) =>
        new(TemplateAttachments.Type, language, scope, FileName, TemplatePartKind.File);
}
