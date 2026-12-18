using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit.Contracts;

/// <summary>
/// The use cases of the static files of <see cref="ITemplateQueries"/> (D617). Each test method uses a file of its own, with
/// the name of the method in small letters, because each static file has the message type <see cref="TemplateAttachments.Type"/>.
/// </summary>
public abstract partial class TemplateQueriesTestsBase<T>
{
    private const string _fileHex = "25504446";

    private readonly string _fileName = TestContext.Current.TestMethod!.MethodName.ToLowerInvariant() + ".pdf";

    [Fact]
    public async Task GetTemplateFileAsync_SavedFile_GivesItsBytesAndVersion()
    {
        // Arrange
        await using var host = await AHostAsync();
        var entry = await SaveFileOnTheServerAsync(host, TenantKey.None, AFileLookup());

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal((_fileHex, entry.Version), (Convert.ToHexString(file.Value.Content.Span), file.Value.Key.Version));
    }

    [Fact]
    public async Task GetTemplateFileAsync_MissingFile_GivesNotFound()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal(404, file.Failure?.Type.Code);
    }

    [Theory]
    [InlineData("a name with a capital letter", "Attachments", "Terms.pdf", TemplatePartKind.File)]
    [InlineData("another message type", "TestEvent", "terms.pdf", TemplatePartKind.File)]
    [InlineData("a kind of a text", "Attachments", "terms.pdf", TemplatePartKind.PlainText)]
    public async Task GetTemplateFileAsync_InvalidLookup_GivesValidationFailed_D613(string row, string type, string name, TemplatePartKind kind)
    {
        // Arrange
        await using var host = await AHostAsync();
        var lookup = new TemplateLookup(new MessageType(type), "en", Scope: null, name, kind); // the row breaks one rule of a static file

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(lookup, Ct);

        // Assert
        Assert.Equal((row, 400), (row, file.Failure?.Type.Code));
    }

    [Fact]
    public async Task GetTemplateFileAsync_UnknownLanguageAndANameThatBreaksTheRule_GivesTheErrorOfTheName()
    {
        // Arrange
        await using var host = await AHostAsync();
        var lookup = AFileLookup(language: "xx") with { Part = "Terms.pdf" };

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(lookup, Ct);

        // Assert
        var rule = TemplateLookupRules.CheckFile(lookup);
        Assert.Equal((true, rule), (rule is not null, file.Failure));
    }

    [Fact]
    public async Task GetTemplateFileAsync_UnknownLanguage_GivesValidationFailed()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(AFileLookup(language: "xx"), Ct); // xx is no culture

        // Assert
        Assert.Equal(400, file.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTemplateAsync_LookupOfTheKindFile_GivesValidationFailed_D617()
    {
        // Arrange
        await using var host = await AHostAsync();
        var entry = await SaveOnTheServerAsync(host, TenantKey.None, ALookup(), "Order of {{Name}}");

        // Act
        var source = await host.Service(TenantKey.None).GetTemplateAsync(entry.Lookup with { Kind = TemplatePartKind.File }, Ct); // a static file is no text

        // Assert
        Assert.Equal(400, source.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTemplatesAsync_TypeAttachments_GivesTheEntryOfTheSavedFileWithItsVersionText()
    {
        // Arrange
        await using var host = await AHostAsync();
        var entry = await SaveFileOnTheServerAsync(host, TenantKey.None, AFileLookup(scope: "files"));
        var expected = new DateTime(entry.Version, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

        // Act
        var entries = await host.Service(TenantKey.None).GetTemplatesAsync(new TemplateQuery { Type = TemplateAttachments.Type, Scope = "files" }, Ct);

        // Assert
        var listed = Assert.Single(entries.Value, listed => listed.Lookup.Part == _fileName);
        Assert.Equal((AFileLookup(scope: "files"), entry.Version, expected), (listed.Lookup, listed.Version, listed.VersionText));
    }

    [Fact]
    public async Task GetTemplateFileAsync_EmbeddedStore_ReadsTheFile()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(static b => b
            .UseEmbeddedTemplates(Assembly.GetExecutingAssembly(), EmbeddedTemplateFiles.Prefix)
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>)));

        // Act
        var file = await host.Service(TenantKey.None).GetTemplateFileAsync(AFileLookup(language: "hu-HU") with { Part = "terms.pdf" }, Ct);

        // Assert
        Assert.Equal((false, 0), (file.IsFailure, file.Value.Key.Version));
    }

    [Fact]
    public async Task GetTemplateFileAsync_QueriesOfATenant_ReadOnlyTheStoreOfTheTenant()
    {
        // Arrange
        await using var host = await AHostAsync();
        var entry = await SaveFileOnTheServerAsync(host, _t1, AFileLookup());

        // Act
        var tenant = await host.Service(_t1).GetTemplateFileAsync(AFileLookup(), Ct);
        var shared = await host.Service(TenantKey.None).GetTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal((entry.Version, 404), (tenant.Value?.Key.Version, shared.Failure?.Type.Code));
    }

    private static async Task<TemplateEntry> SaveFileOnTheServerAsync(IManagementTestHost<T> host, TenantKey key, TemplateLookup lookup)
    {
        var saved = await host.Server.GetRequiredKeyedService<ITemplateCommands>(key).SaveTemplateFileAsync(lookup, Convert.FromHexString(_fileHex), 0, Ct);
        Assert.False(saved.IsFailure);
        return saved.Value;
    }

    private TemplateLookup AFileLookup(string language = "en", string? scope = null) =>
        new(TemplateAttachments.Type, language, scope, _fileName, TemplatePartKind.File);
}
