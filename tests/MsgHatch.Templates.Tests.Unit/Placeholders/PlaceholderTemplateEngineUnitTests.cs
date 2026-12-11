using System.Globalization;
using Microsoft.Extensions.Options;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.Tests.Unit.Contracts;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit.Placeholders;

/// <summary>
/// The placeholder engine: the use cases of the engine contract, and the rules that only this engine has: the parser
/// rules, the cache of the parsed templates, and the fallback of D123 for one part (section 4.10, D214).
/// </summary>
public sealed class PlaceholderTemplateEngineUnitTests(PlaceholderTemplateTestData testData)
    : TemplateEngineTestsBase<PlaceholderTemplateEngine<OrderEmail>>(
        new PlaceholderTemplateEngine<OrderEmail>(tenantStore: null, testData.Store, Options.Create(new MsgHatchOptions()), Options.Create(new TemplateCacheOptions())), testData),
        IClassFixture<PlaceholderTemplateTestData>
{
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private static readonly string[] _tenantWithScope =
        ["tenant:hu:acme", "tenant:hu:", "shared:hu:acme", "shared:hu:", "tenant:en:acme", "tenant:en:", "shared:en:acme", "shared:en:"];

    private static readonly string[] _sharedWithScope = ["shared:hu:acme", "shared:hu:", "shared:en:acme", "shared:en:"];

    private static readonly string[] _tenantWithNoScope = ["tenant:hu:", "shared:hu:", "tenant:en:", "shared:en:"];

    private static readonly string[] _sharedWithNoScope = ["shared:hu:", "shared:en:"];

    public static TheoryData<string, string, string> ParserRows => new()
    {
        { "literal text", "Order shipped", "Order shipped" },
        { "one placeholder", "Hello {{Name}}", "Hello Client 1" },
        { "two placeholders", "{{Name}}: {{Count}}", "Client 1: 3" },
        { "a placeholder at the start and the end", "{{Count}}x{{Count}}", "3x3" },
        { "a name with an underscore and a digit", "[{{Code_1}}]", "[C1]" },
        { "a null nullable property", "[{{Note}}]", "[]" },
        { "closing braces outside a placeholder", "a }} b", "a }} b" },
        { "single braces", "a { b } c", "a { b } c" },
        { "an unclosed placeholder", "Hello {{Name", "422" },
        { "a name with a space", "{{ Name }}", "422" },
        { "a name with a dash", "{{Na-me}}", "422" },
        { "an empty name", "{{}}", "422" },
        { "three braces", "{{{Name}}}", "422" },
        { "an unknown name", "{{Unknown}}", "422" },
        { "a name in another case", "{{name}}", "422" },
    };


    public static TheoryData<string, bool, string?, string[], string, string[]> FallbackRows => new()
    {
        { "tenant, scope, lookup 1", true, "acme", _tenantWithScope, "tenant:hu:acme", _tenantWithScope[..1] },
        { "tenant, scope, lookup 2", true, "acme", _tenantWithScope[1..], "tenant:hu:", _tenantWithScope[..2] },
        { "tenant, scope, lookup 3", true, "acme", _tenantWithScope[2..], "shared:hu:acme", _tenantWithScope[..3] },
        { "tenant, scope, lookup 4", true, "acme", _tenantWithScope[3..], "shared:hu:", _tenantWithScope[..4] },
        { "tenant, scope, lookup 5", true, "acme", _tenantWithScope[4..], "tenant:en:acme", _tenantWithScope[..5] },
        { "tenant, scope, lookup 6", true, "acme", _tenantWithScope[5..], "tenant:en:", _tenantWithScope[..6] },
        { "tenant, scope, lookup 7", true, "acme", _tenantWithScope[6..], "shared:en:acme", _tenantWithScope[..7] },
        { "tenant, scope, lookup 8", true, "acme", _tenantWithScope[7..], "shared:en:", _tenantWithScope },
        { "no tenant, scope, lookup 1", false, "acme", _tenantWithScope, "shared:hu:acme", _sharedWithScope[..1] },
        { "no tenant, scope, lookup 2", false, "acme", ["tenant:hu:acme", "tenant:hu:", "shared:hu:", "shared:en:acme", "shared:en:"], "shared:hu:", _sharedWithScope[..2] },
        { "no tenant, scope, lookup 3", false, "acme", ["tenant:hu:acme", "tenant:hu:", "shared:en:acme", "shared:en:"], "shared:en:acme", _sharedWithScope[..3] },
        { "no tenant, scope, lookup 4", false, "acme", ["tenant:hu:acme", "tenant:en:acme", "tenant:en:", "shared:en:"], "shared:en:", _sharedWithScope },
        { "tenant, no scope, lookup 1", true, null, _tenantWithScope, "tenant:hu:", _tenantWithNoScope[..1] },
        { "tenant, no scope, lookup 2", true, null, ["tenant:hu:acme", "shared:hu:acme", "shared:hu:", "tenant:en:", "shared:en:"], "shared:hu:", _tenantWithNoScope[..2] },
        { "tenant, no scope, lookup 3", true, null, ["shared:hu:acme", "tenant:en:acme", "tenant:en:", "shared:en:"], "tenant:en:", _tenantWithNoScope[..3] },
        { "tenant, no scope, lookup 4", true, null, ["tenant:hu:acme", "tenant:en:acme", "shared:en:acme", "shared:en:"], "shared:en:", _tenantWithNoScope },
        { "no tenant, no scope, lookup 1", false, null, _tenantWithScope, "shared:hu:", _sharedWithNoScope[..1] },
        { "no tenant, no scope, lookup 2", false, null, ["tenant:hu:", "shared:hu:acme", "tenant:en:", "shared:en:acme", "shared:en:"], "shared:en:", _sharedWithNoScope },
    };

    [Theory]
    [MemberData(nameof(ParserRows))]
    public async Task PrepareAsync_PlaceholderSyntax_GivesTheRuleOfTheParser(string row, string text, string expectedOutcome)
    {
        // Arrange
        var store = AStoreWith(PlaceholderTemplateTestData.ASource(text));

        // Act
        var outcome = await OutcomeOfAsync(EngineWith(tenantStore: null, store), ARequest());

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
        await store.Received(1).FindAsync(ALookup(), Ct);
    }

    [Theory]
    [MemberData(nameof(ParserRows))]
    public async Task CheckAsync_PlaceholderSyntax_GivesTheIssueOfTheParserWithNoStoreRead(string row, string text, string expectedOutcome)
    {
        // Arrange
        var store = Substitute.For<ITemplateStore>();

        // Act
        var issues = await EngineWith(tenantStore: null, store).CheckAsync(ALookup(), text, Ct);

        // Assert
        Assert.Equal((row, expectedOutcome == "422" ? 1 : 0, 0), (row, issues.Value.Count, store.ReceivedCalls().Count()));
    }

    [Theory]
    [InlineData(TemplatePartKind.PlainText)]
    [InlineData(TemplatePartKind.Html)]
    public async Task PrepareAsync_UnknownPlaceholderInAPartOfEachKind_GivesTemplateInvalid(TemplatePartKind kind)
    {
        // Arrange
        var store = AStoreWith(PlaceholderTemplateTestData.ASource("<p>{{Unknown}}</p>"));

        // Act
        var result = await EngineWith(tenantStore: null, store).PrepareAsync(ARequest(kind: kind), Ct);

        // Assert
        Assert.Equal(422, CodeOf(result));
        await store.Received(1).FindAsync(ALookup(kind), Ct);
    }

    [Fact]
    public async Task PrepareAsync_SourceWithTheKeyOfAParsedTemplate_UsesTheParsedTemplate()
    {
        // Arrange
        const string firstText = "First";
        var key = new TemplateKey(Guid.NewGuid().ToString(), 7);
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(new TemplateSource(key, firstText))),
            ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(new TemplateSource(key, "Second"))));
        var engine = EngineWith(tenantStore: null, store);
        await engine.PrepareAsync(ARequest(), Ct);

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest());

        // Assert
        Assert.Equal(firstText, outcome);
        await store.Received(2).FindAsync(ALookup(), Ct);
    }

    [Fact]
    public async Task PrepareAsync_TwoStoresWithTheSameKeyAndOtherTexts_GivesTwoTemplates()
    {
        // Arrange
        var key = FixedKeyTemplateStores.ANewKey();
        var tenantStore = FixedKeyTemplateStores.With(new() { [ALookupIn("hu", scope: null)] = new TemplateSource(key, "Tenant") });
        var sharedStore = FixedKeyTemplateStores.With(new() { [ALookupIn("en", scope: null)] = new TemplateSource(key, "Shared") });
        var engine = EngineWith(tenantStore, sharedStore);
        var ofTheTenant = await OutcomeOfAsync(engine, ARequest("hu"));

        // Act
        var ofTheSharedStore = await OutcomeOfAsync(engine, ARequest("en"));

        // Assert
        Assert.Equal(("Tenant", "Shared"), (ofTheTenant, ofTheSharedStore));
    }

    [Theory]
    [InlineData(1024, "A first")]
    [InlineData(1025, "A second")]
    public async Task PrepareAsync_Entry1025OfOneStore_ClearsTheCacheOfThatStoreOnly(int entries, string expectedOfA)
    {
        // Arrange
        var key = FixedKeyTemplateStores.ANewKey();
        var sourcesOfA = new Dictionary<TemplateLookup, TemplateSource> { [ALookup()] = new(key, "A first") };
        var sourcesOfB = new Dictionary<TemplateLookup, TemplateSource> { [ALookup()] = new(key, "B first") };
        var engineOfA = EngineWith(tenantStore: null, FixedKeyTemplateStores.With(sourcesOfA));
        var engineOfB = EngineWith(tenantStore: null, FixedKeyTemplateStores.With(sourcesOfB));
        await engineOfA.PrepareAsync(ARequest(), Ct);
        await engineOfB.PrepareAsync(ARequest(), Ct);
        sourcesOfA[ALookup()] = new(key, "A second");
        sourcesOfB[ALookup()] = new(key, "B second");
        await PrepareOtherPartsAsync(engineOfA, sourcesOfA, entries - 1);

        // Act
        var ofA = await OutcomeOfAsync(engineOfA, ARequest());
        var ofB = await OutcomeOfAsync(engineOfB, ARequest());

        // Assert
        Assert.Equal((expectedOfA, "B first"), (ofA, ofB));
    }

    [Theory]
    [InlineData(2, "First changed")]
    [InlineData(3, "First")]
    public async Task PrepareAsync_ThirdVersionOfATemplate_ClearsTheCacheAtMaxEntries_D500(int maxEntries, string expectedOfTheFirstVersion)
    {
        // Arrange
        var id = Guid.NewGuid().ToString();
        var sources = new Dictionary<TemplateLookup, TemplateSource> { [ALookup()] = new(new(id, 1), "First") };
        var engine = EngineWith(tenantStore: null, FixedKeyTemplateStores.With(sources), maxEntries);
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 2), "Second");
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 3), "Third");
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 1), "First changed"); // a parse shows the changed text of the first version

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest());

        // Assert
        Assert.Equal(expectedOfTheFirstVersion, outcome);
    }

    [Fact]
    public async Task Engine_HostWithTheCacheLimit2_GivesThatLimitToThePlaceholderEngine_D504()
    {
        // Arrange
        var id = Guid.NewGuid().ToString();
        var sources = new Dictionary<TemplateLookup, TemplateSource> { [ALookup()] = new(new(id, 1), "First") };
        await using var host = new EngineHost(tenantStore: null, FixedKeyTemplateStores.With(sources), maxEntries: 2);
        var engine = host.Engine(TenantKey.None);
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 2), "Second");
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 3), "Third");
        await engine.PrepareAsync(ARequest(), Ct);
        sources[ALookup()] = new(new(id, 1), "First changed"); // a parse shows the changed text of the first version

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest());

        // Assert
        Assert.Equal("First changed", outcome); // the engine of PlaceholderTemplates.Engine cleared its cache at the limit 2 of the host
    }

    [Fact]
    public async Task PrepareAsync_SourceWithANewVersion_ParsesItAgain()
    {
        // Arrange
        const string secondText = "Second";
        var id = Guid.NewGuid().ToString();
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(new TemplateSource(new(id, 1), "First"))),
            ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(new TemplateSource(new(id, 2), secondText))));
        var engine = EngineWith(tenantStore: null, store);
        await engine.PrepareAsync(ARequest(), Ct);

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest());

        // Assert
        Assert.Equal(secondText, outcome);
        await store.Received(2).FindAsync(ALookup(), Ct);
    }

    [Fact]
    public async Task PrepareAsync_OneSourceAsTwoKinds_GivesATemplateOfEachKind()
    {
        // Arrange
        var store = AStoreWith(PlaceholderTemplateTestData.ASource("<{{Name}}>"));
        var engine = EngineWith(tenantStore: null, store);

        // Act
        var html = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), "<b>");
        var text = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.PlainText), "<b>");

        // Assert
        Assert.Equal(("<&lt;b&gt;>", "<<b>>"), (html, text));
        await store.Received(1).FindAsync(ALookup(TemplatePartKind.Html), Ct);
        await store.Received(1).FindAsync(ALookup(TemplatePartKind.PlainText), Ct);
    }

    [Fact]
    public async Task RenderAsync_LongValuesInAnHtmlPart_RenderWhole()
    {
        // Arrange
        var name = new string('<', 300);
        var store = AStoreWith(PlaceholderTemplateTestData.ASource("<p>{{Name}}</p>"));
        var template = await EngineWith(tenantStore: null, store).PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);

        // Act
        var rendered = await template.Value.RenderAsync(APayload(name: name), CultureInfo.InvariantCulture, Ct);

        // Assert
        Assert.Equal("<p>" + string.Concat(Enumerable.Repeat("&lt;", 300)) + "</p>", rendered.Value);
        await store.Received(1).FindAsync(ALookup(TemplatePartKind.Html), Ct);
    }

    [Fact]
    public async Task RenderAsync_WriterThatAsksForMemory_RendersTheValue()
    {
        // Arrange
        var store = AStoreWith(PlaceholderTemplateTestData.ASource("[{{Name}}]"));
        var engine = new PlaceholderTemplateEngine<MemoryWriterPayload>(
            tenantStore: null, store, Options.Create(new MsgHatchOptions { DefaultLanguage = "en" }), Options.Create(new TemplateCacheOptions()));
        var template = await engine.PrepareAsync(ARequest(), Ct);

        // Act
        var rendered = await template.Value.RenderAsync(new MemoryWriterPayload("Client 1"), CultureInfo.InvariantCulture, Ct);

        // Assert
        Assert.Equal("[Client 1]", rendered.Value);
        await store.Received(1).FindAsync(ALookup(), Ct);
    }

    [Theory]
    [MemberData(nameof(FallbackRows))]
    public async Task PrepareAsync_TemplatesOfTheFallbackFromTheContainer_GivesTheFirstTemplateInTheOrderOfD123(
        string row, bool withTenant, string? scope, string[] seeded, string expectedTemplate, string[] expectedLookups)
    {
        // Arrange
        var stores = new FallbackStores(seeded);
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        var outcome = await OutcomeOfAsync(host.Engine(withTenant ? _t1 : TenantKey.None), ARequest("hu") with { Scope = scope });

        // Assert
        Assert.Equal((row, expectedTemplate), (row, outcome));
        Assert.Equal((row, string.Join(", ", expectedLookups)), (row, string.Join(", ", stores.Lookups)));
    }

    [Fact]
    public async Task PrepareAsync_NoTemplate_LooksUpTheEightTemplatesInTheOrderOfD123AndGivesNotFound()
    {
        // Arrange
        const string language = "hu";
        const string scope = "acme";
        var stores = new FallbackStores([]);
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        var result = await host.Engine(_t1).PrepareAsync(ARequest(language) with { Scope = scope }, Ct);

        // Assert
        Assert.Equal(404, CodeOf(result));
        Assert.Equal(_tenantWithScope, stores.Lookups);
        await stores.Tenant.Received(1).FindAsync(ALookupIn(language, scope), Ct);
        await stores.Tenant.Received(1).FindAsync(ALookupIn(language, scope: null), Ct);
        await stores.Tenant.Received(1).FindAsync(ALookupIn("en", scope), Ct);
        await stores.Tenant.Received(1).FindAsync(ALookupIn("en", scope: null), Ct);
        await stores.Shared.Received(1).FindAsync(ALookupIn(language, scope), Ct);
        await stores.Shared.Received(1).FindAsync(ALookupIn(language, scope: null), Ct);
        await stores.Shared.Received(1).FindAsync(ALookupIn("en", scope), Ct);
        await stores.Shared.Received(1).FindAsync(ALookupIn("en", scope: null), Ct);
    }

    [Fact]
    public async Task PrepareAsync_TenantKeyAndNoTenantTemplateStore_LooksUpOnlyTheSharedStore()
    {
        // Arrange
        var stores = new FallbackStores([]);
        await using var host = new EngineHost(tenantStore: null, stores.Shared);

        // Act
        await host.Engine(_t1).PrepareAsync(ARequest("hu") with { Scope = "acme" }, Ct);

        // Assert
        Assert.Equal(["shared:hu:acme", "shared:hu:", "shared:en:acme", "shared:en:"], stores.Lookups);
    }

    [Fact]
    public async Task PrepareAsync_RequestInTheDefaultLanguage_LooksUpEachTemplateOneTime()
    {
        // Arrange
        var stores = new FallbackStores([]);
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        await host.Engine(_t1).PrepareAsync(ARequest("en") with { Scope = "acme" }, Ct);

        // Assert
        Assert.Equal(["tenant:en:acme", "tenant:en:", "shared:en:acme", "shared:en:"], stores.Lookups);
    }

    [Fact]
    public async Task PrepareAsync_OptionalRequestWithNoTemplateOfItsLanguageAndScope_LooksUpOnlyThemAndGivesNotFound()
    {
        // Arrange
        var stores = new FallbackStores(["tenant:en:", "shared:hu:"]);
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        var result = await host.Engine(_t1).PrepareAsync(ARequest("hu") with { Scope = "acme", Optional = true }, Ct);

        // Assert
        Assert.Equal(404, CodeOf(result));
        Assert.Equal(["tenant:hu:acme", "shared:hu:acme"], stores.Lookups);
    }

    [Fact]
    public async Task PrepareAsync_OptionalRequestWithATemplateOfItsLanguageAndScopeInTheSharedStore_GivesIt()
    {
        // Arrange
        const string seeded = "shared:hu:acme";
        var stores = new FallbackStores([seeded]);
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        var outcome = await OutcomeOfAsync(host.Engine(_t1), ARequest("hu") with { Scope = "acme", Optional = true });

        // Assert
        Assert.Equal(seeded, outcome);
        Assert.Equal(["tenant:hu:acme", "shared:hu:acme"], stores.Lookups);
    }

    [Fact]
    public async Task PrepareAsync_StoreError_GivesTheErrorAndLooksUpNoOtherTemplate()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var stores = new FallbackStores(_tenantWithScope) { TenantError = error };
        await using var host = new EngineHost(stores.Tenant, stores.Shared);

        // Act
        var result = await host.Engine(_t1).PrepareAsync(ARequest("hu") with { Scope = "acme" }, Ct);

        // Assert
        Assert.Same(error, result.Failure);
        Assert.Equal(["tenant:hu:acme"], stores.Lookups);
    }

    private TemplateLookup ALookupIn(string language, string? scope) => ALookup() with { Language = language, Scope = scope };

    /// <summary>Seeds a part with a key of its own for each count, and prepares each one, so each one is an entry of the cache of the store.</summary>
    private async Task PrepareOtherPartsAsync(PlaceholderTemplateEngine<OrderEmail> engine, Dictionary<TemplateLookup, TemplateSource> sources, int count)
    {
        foreach (var part in Enumerable.Range(1, count).Select(static number => $"part{number}"))
        {
            sources[ALookup() with { Part = part }] = new(FixedKeyTemplateStores.ANewKey(), part);
            await engine.PrepareAsync(ARequest() with { Part = part }, Ct);
        }
    }

    private static PlaceholderTemplateEngine<OrderEmail> EngineWith(ITemplateStore? tenantStore, ITemplateStore sharedStore, int maxEntries = 1_024) =>
        new(tenantStore, sharedStore, Options.Create(new MsgHatchOptions { DefaultLanguage = "en" }), Options.Create(new TemplateCacheOptions { MaxEntries = maxEntries }));

    private static ITemplateStore AStoreWith(TemplateSource source)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(source)));
        return store;
    }

    private static async Task<string> OutcomeOfAsync(ITemplateEngine<OrderEmail> engine, TemplateRequest request, string name = "Client 1")
    {
        var template = await engine.PrepareAsync(request, Ct);
        if (template.IsFailure)
        {
            return template.Failure.Type.Code.ToString(CultureInfo.InvariantCulture);
        }

        var rendered = await template.Value.RenderAsync(
            new OrderEmail(name, 3, 1234.5m, ShippedAt, Note: null, Code_1: "C1"), CultureInfo.InvariantCulture, Ct);
        return rendered.Value;
    }
}
