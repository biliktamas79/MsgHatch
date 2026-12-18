using System.Globalization;
using System.Reflection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit.Contracts;

/// <summary>
/// The use cases of the static files of <see cref="ITemplateCommands"/> (D617): the rules of a file lookup, the size limit, the
/// expected version, and the store of each tenant key. Each test method uses a file of its own, with the name of the method in
/// small letters.
/// </summary>
public abstract partial class TemplateCommandsTestsBase<T>
{
    private const string _fileHex = "25504446";

    private readonly string _fileName = TestContext.Current.TestMethod!.MethodName.ToLowerInvariant() + ".pdf";

    [Fact]
    public async Task SaveTemplateFileAsync_NewFile_GivesTheEntryWithTheVersionTextAndWritesTheBytes()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var saved = await host.Service(TenantKey.None).SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString(_fileHex), 0, Ct);

        // Assert
        Assert.Equal(
            (AFileLookup(), new DateTime(saved.Value.Version, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture), _fileHex),
            (saved.Value.Lookup, saved.Value.VersionText, Convert.ToHexString(File.ReadAllBytes(SharedFilePathOf()))));
    }

    [Fact]
    public async Task SaveTemplateFileAsync_OldVersion_GivesConflictAndKeepsTheBytes()
    {
        // Arrange
        await using var host = await AHostAsync();
        var commands = host.Service(TenantKey.None);
        var first = await commands.SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString("01"), 0, Ct);
        await commands.SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString(_fileHex), first.Value.Version, Ct);

        // Act
        var result = await commands.SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString("02"), first.Value.Version, Ct);

        // Assert
        Assert.Equal((409, _fileHex), (result.Failure?.Type.Code, Convert.ToHexString(File.ReadAllBytes(SharedFilePathOf()))));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(4, null)]
    [InlineData(5, 400)]
    public async Task SaveTemplateFileAsync_Size_GivesTheCodeOfTheLimitOfTheOptions(int bytes, int? expected)
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(
            b => b.UseFileTemplates(folder.Root),
            new Dictionary<string, string?> { ["MsgHatch:TemplateFiles:MaxFileBytes"] = "4" }));

        var name = $"size-{bytes}-{_fileName}";

        // Act
        var saved = await host.Service(TenantKey.None).SaveTemplateFileAsync(AFileLookup() with { Part = name }, new byte[bytes], 0, Ct);

        // Assert
        Assert.Equal((expected, expected is null), (saved.Failure?.Type.Code, File.Exists(Path.Combine(folder.Root, "Attachments", $"en.{name}"))));
    }

    [Theory]
    [InlineData("a name with a capital letter", "Attachments", "Terms.pdf", TemplatePartKind.File)]
    [InlineData("another message type", "TestEvent", "terms.pdf", TemplatePartKind.File)]
    [InlineData("a kind of a text", "Attachments", "terms.pdf", TemplatePartKind.Html)]
    public async Task SaveAndDeleteTemplateFileAsync_InvalidLookup_GiveValidationFailedAndWriteNoFile_D613(
        string row, string type, string name, TemplatePartKind kind)
    {
        // Arrange
        await using var host = await AHostAsync();
        var lookup = new TemplateLookup(new MessageType(type), "en", "invalid-files", name, kind); // the row breaks one rule of a static file

        // Act
        var save = await host.Service(TenantKey.None).SaveTemplateFileAsync(lookup, Convert.FromHexString(_fileHex), 0, Ct);
        var delete = await host.Service(TenantKey.None).DeleteTemplateFileAsync(lookup, Ct);

        // Assert
        Assert.Equal((row, 400, 400, false), (row, save.Failure?.Type.Code, delete?.Type.Code, Directory.Exists(Path.Combine(folder.Root, "invalid-files"))));
    }

    [Fact]
    public async Task DeleteTemplateAsync_LookupOfTheKindFile_GivesValidationFailedAndKeepsTheTextOfThePart_D617()
    {
        // Arrange
        await using var host = await AHostAsync();
        var commands = host.Service(TenantKey.None);
        await commands.SaveTemplateAsync(ALookup(), "Order of {{Name}}", 0, Ct);

        // Act
        var error = await commands.DeleteTemplateAsync(ALookup(kind: TemplatePartKind.File), Ct); // a static file is no text

        // Assert
        Assert.Equal((400, true), (error?.Type.Code, File.Exists(SharedPathOf("subject.txt"))));
    }

    [Fact]
    public async Task DeleteTemplateFileAsync_SavedFile_RemovesIt()
    {
        // Arrange
        await using var host = await AHostAsync();
        await host.Service(TenantKey.None).SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString(_fileHex), 0, Ct);

        // Act
        var error = await host.Service(TenantKey.None).DeleteTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal((null, false), (error, File.Exists(SharedFilePathOf())));
    }

    [Fact]
    public async Task DeleteTemplateFileAsync_MissingFile_GivesNoError()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var error = await host.Service(TenantKey.None).DeleteTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task SaveTemplateFileAsync_EmbeddedStore_GivesValidationFailed()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(static b => b
            .UseEmbeddedTemplates(Assembly.GetExecutingAssembly(), EmbeddedTemplateFiles.Prefix)));

        // Act
        var save = await host.Service(TenantKey.None).SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString(_fileHex), 0, Ct);

        // Assert
        Assert.Equal(400, save.Failure?.Type.Code);
    }

    [Fact]
    public async Task SaveTemplateFileAsync_CommandsOfATenant_WriteOnlyTheStoreOfTheTenant()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        await host.Service(_t1).SaveTemplateFileAsync(AFileLookup(), Convert.FromHexString(_fileHex), 0, Ct);

        // Assert
        Assert.Equal(
            (true, false),
            (File.Exists(Path.Combine(folder.Parent, "tenants", "t1", "Attachments", $"en.{_fileName}")), File.Exists(SharedFilePathOf())));
    }

    private TemplateLookup AFileLookup(string language = "en") => new(TemplateAttachments.Type, language, Scope: null, _fileName, TemplatePartKind.File);

    private string SharedFilePathOf() => Path.Combine(folder.Root, "Attachments", $"en.{_fileName}");
}
