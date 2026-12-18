using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>
/// The template selector that each template engine uses (D205). The fallback tests of D123 are in
/// <c>PlaceholderTemplateEngineUnitTests</c>.
/// </summary>
public sealed class TemplateSelectorUnitTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_DefaultLanguageThatIsNullEmptyOrWhiteSpace_ThrowsArgumentException(string? defaultLanguage)
    {
        // Act
        var exception = Record.Exception(() => new TemplateSelector(tenantStore: null, sharedStore: null, defaultLanguage!));

        // Assert
        Assert.IsAssignableFrom<ArgumentException>(exception);
    }

    [Fact]
    public async Task FindAsync_CompanyFolderWithOnlyASubject_GivesTheSubjectOfTheCompanyAndTheBodyOfTheDefaultFolder()
    {
        // Arrange
        var store = new EmbeddedResourceTemplateStore(typeof(TemplateSelectorUnitTests).Assembly, EmbeddedTemplateFiles.Prefix);
        var selector = new TemplateSelector(tenantStore: null, store, "en");
        var type = new MessageType("TestEvent");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var subject = await selector.FindAsync(new TemplateRequest(type, "en", "42", "subject", TemplatePartKind.PlainText), ct);
        var body = await selector.FindAsync(new TemplateRequest(type, "en", "42", "body", TemplatePartKind.Html), ct);

        // Assert
        Assert.Equal(("Company 42 order {{OrderNumber}}", "<p>Hello {{Name}}</p>"), (subject.Value.Source.Text, body.Value.Source.Text));
    }

    [Fact]
    public async Task FindAsync_CompanyFolderWithASubjectAndABody_GivesBothPartsOfTheCompany()
    {
        // Arrange
        var store = new EmbeddedResourceTemplateStore(typeof(TemplateSelectorUnitTests).Assembly, EmbeddedTemplateFiles.Prefix);
        var selector = new TemplateSelector(tenantStore: null, store, "en");
        var type = new MessageType("TestEvent");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var subject = await selector.FindAsync(new TemplateRequest(type, "en", "acme", "subject", TemplatePartKind.PlainText), ct);
        var body = await selector.FindAsync(new TemplateRequest(type, "en", "acme", "body", TemplatePartKind.Html), ct);

        // Assert
        Assert.Equal(("Acme order {{OrderNumber}}", "<p>Acme {{Name}}</p>"), (subject.Value.Source.Text, body.Value.Source.Text));
    }

    [Fact]
    public async Task FindAsync_PartWithNoTranslation_GivesThePartOfTheDefaultLanguage()
    {
        // Arrange
        var store = new EmbeddedResourceTemplateStore(typeof(TemplateSelectorUnitTests).Assembly, EmbeddedTemplateFiles.Prefix);
        var selector = new TemplateSelector(tenantStore: null, store, "en");
        var type = new MessageType("OrderShipped");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var subject = await selector.FindAsync(new TemplateRequest(type, "hu", Scope: null, "subject", TemplatePartKind.PlainText), ct);
        var text = await selector.FindAsync(new TemplateRequest(type, "hu", Scope: null, "body", TemplatePartKind.PlainText), ct);

        // Assert
        Assert.Equal((OrderShippedText("hu", "subject.txt"), OrderShippedText("en", "body.txt")), (subject.Value.Source.Text, text.Value.Source.Text));
    }

    [Fact]
    public async Task FindAsync_DefaultLanguageInAnotherCase_GivesThePartOfTheDefaultLanguage_H8()
    {
        // Arrange
        var store = new EmbeddedResourceTemplateStore(typeof(TemplateSelectorUnitTests).Assembly, EmbeddedTemplateFiles.Prefix);
        var selector = new TemplateSelector(tenantStore: null, store, "en");
        var type = new MessageType("OrderShipped");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var subject = await selector.FindAsync(new TemplateRequest(type, "EN", Scope: null, "subject", TemplatePartKind.PlainText), ct);

        // Assert
        Assert.Equal((OrderShippedText("en", "subject.txt"), "en"), (subject.Value.Source.Text, subject.Value.Lookup.Language));
    }

    private static string OrderShippedText(string language, string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TemplateFiles", $"OrderShipped.{language}.{file}"));

    public static TheoryData<string, string[], string, bool, string, string?> FileFallbackRows => new()
    {
        { "the tenant with the scope", ["tenant:hu:acme", "shared:hu:acme"], "tenant:hu:acme", true, "hu", "acme" },
        { "the tenant with no scope", ["tenant:hu:", "shared:hu:acme"], "tenant:hu:", true, "hu", null },
        { "the shared store with the scope", ["shared:hu:acme", "tenant:en:acme"], "shared:hu:acme", false, "hu", "acme" },
        { "the shared store with no scope", ["shared:hu:", "tenant:en:acme"], "shared:hu:", false, "hu", null },
        { "the default language in the tenant", ["tenant:en:acme", "shared:en:"], "tenant:en:acme", true, "en", "acme" },
        { "the default language with no scope in the shared store", ["shared:en:"], "shared:en:", false, "en", null },
    };

    [Theory]
    [MemberData(nameof(FileFallbackRows))]
    public async Task FindFileAsync_FilesOfTheFallback_GivesTheFirstFileInTheOrderOfD123WithItsLookupAndItsStore(
        string row, string[] seeded, string expectedId, bool expectedFromTenantStore, string expectedLanguage, string? expectedScope)
    {
        // Arrange
        var stores = new FallbackStores(seeded);
        var selector = new TemplateSelector(stores.Tenant, stores.Shared, "en");

        // Act
        var result = await selector.FindFileAsync(AFileRequest("hu", "acme"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            (row, expectedId, expectedFromTenantStore, expectedLanguage, expectedScope),
            (row, result.Value.File.Key.Id, result.Value.FromTenantStore, result.Value.Lookup.Language, result.Value.Lookup.Scope));
    }

    [Fact]
    public async Task FindFileAsync_NoFile_LooksUpTheEightFilesInTheOrderOfD123AndGivesNotFound()
    {
        // Arrange
        var stores = new FallbackStores([]);
        var selector = new TemplateSelector(stores.Tenant, stores.Shared, "en");

        // Act
        var result = await selector.FindFileAsync(AFileRequest("hu", "acme"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FailureTypes.NotFound, result.Failure?.Type);
        Assert.Equal(
            ["tenant:hu:acme", "tenant:hu:", "shared:hu:acme", "shared:hu:", "tenant:en:acme", "tenant:en:", "shared:en:acme", "shared:en:"],
            stores.Lookups);
    }

    [Fact]
    public async Task FindFileAsync_NoTenantStore_LooksUpOnlyTheSharedStore()
    {
        // Arrange
        var stores = new FallbackStores([]);
        var selector = new TemplateSelector(tenantStore: null, stores.Shared, "en");

        // Act
        await selector.FindFileAsync(AFileRequest("hu", "acme"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["shared:hu:acme", "shared:hu:", "shared:en:acme", "shared:en:"], stores.Lookups);
    }

    [Fact]
    public async Task FindFileAsync_RequestInTheDefaultLanguageWithNoScope_LooksUpEachStoreOneTime()
    {
        // Arrange
        var stores = new FallbackStores([]);
        var selector = new TemplateSelector(stores.Tenant, stores.Shared, "en");

        // Act
        await selector.FindFileAsync(AFileRequest("en", scope: null), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["tenant:en:", "shared:en:"], stores.Lookups);
    }

    [Fact]
    public async Task FindFileAsync_ErrorOfTheTenantStore_GivesTheErrorAndLooksUpNoOtherFile()
    {
        // Arrange
        var stores = new FallbackStores(["shared:hu:acme"]) { TenantError = new Failure(FailureTypes.Unavailable, "The store is down.") };
        var selector = new TemplateSelector(stores.Tenant, stores.Shared, "en");

        // Act
        var result = await selector.FindFileAsync(AFileRequest("hu", "acme"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        Assert.Equal(["tenant:hu:acme"], stores.Lookups);
    }

    private static TemplateRequest AFileRequest(string language, string? scope) =>
        new(TemplateAttachments.Type, language, scope, "terms.pdf", TemplatePartKind.File);
}
