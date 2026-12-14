using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Liquid.Tests.Unit.TestTypes;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Liquid.Tests.Unit;

/// <summary>
/// The partials of the Liquid engine (D363, D364): a <c>render</c> tag reads a template of the message type
/// <c>Partials</c> in the language, the template scope, and the kind of the request, with the fallback of D123. Each test
/// names its partial with its message type, so the tests share no partial in the shared store of the class.
/// </summary>
public sealed partial class LiquidTemplateEngineUnitTests
{
    /// <summary>The rows of a render of an html body with a partial. <c>{P}</c> is the name of the partial of the test.</summary>
    public static TheoryData<string, string, string, string> PartialRenderRows => new()
    {
        {
            "a layout with a captured body and the filter raw",
            "{% capture content %}<p>{{ Name }}</p>{% endcapture %}{% render '{P}', content: content %}",
            "<main>{{ content | raw }}</main>",
            "<main><p>&lt;b&gt;Ann&lt;/b&gt;</p></main>"
        },
        { "a partial that reads the payload", "[{% render '{P}' %}]", "<i>{{ Name }}</i>", "[<i>&lt;b&gt;Ann&lt;/b&gt;</i>]" },
        { "a partial that is missing", "{% render '{P}x' %}", "x", "render 422" },
        { "a partial with a parse error", "{% render '{P}' %}", "{{ Name ", "render 422" },
        { "a partial with an unknown name", "{% render '{P}' %}", "{{ Nmae }}", "render 422" },
        { "a partial with an include tag", "{% render '{P}' %}", "{% include '{P}' with Name %}", "render 422" },
        { "a partial that renders itself", "{% render '{P}' %}", "x{% render '{P}' %}", "render 422" },
        { "a partial with an endless loop", "{% render '{P}' %}", "{% for i in (1..200000) %}{% endfor %}", "render 422" },
        { "the steps of a body and a partial over one limit", "{% for i in (1..60000) %}{% endfor %}{% render '{P}' %}", "{% for i in (1..60000) %}{% endfor %}", "render 422" },
        { "the steps of a body and a partial below one limit", "{% for i in (1..40000) %}{% endfor %}{% render '{P}' %}", "{% for i in (1..40000) %}{% endfor %}", "" },
        { "a partial name with a dot", "{% render '{P}.html' %}", "x", "render 422" },
        { "a partial name with a slash", "{% render 'x/{P}' %}", "x", "render 422" },
    };

    public static TheoryData<string, string> PartialLanguageRows => new()
    {
        { "hu", "[hu]" },
        { "de", "[en]" },
    };

    public static TheoryData<string, string?, string> PartialCompanyRows => new()
    {
        { "the company 42 with a folder and no body of its own", "42", "<p>Company 42 frame of Client 1</p>" },
        { "a company with no folder", "acme", "<p>Default frame of Client 1</p>" },
        { "no company", null, "<p>Default frame of Client 1</p>" },
    };

    public static TheoryData<string, bool, string> PartialTenantRows => new()
    {
        { "a partial in the store of the tenant", true, "<p>tenant frame</p>" },
        { "no partial in the store of the tenant", false, "<p>shared frame</p>" },
    };

    private string PartialName => Type.Name;

    [Theory]
    [MemberData(nameof(PartialRenderRows))]
    public async Task RenderAsync_HtmlBodyThatRendersAPartial_GivesTheRuleOfThePartials_D364(string row, string body, string partial, string expectedOutcome)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), WithPartialName(body));
        SeedPartial(partial, "en", TemplatePartKind.Html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("<b>Ann</b>"));

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Fact]
    public async Task RenderAsync_BodyAndPartialOverTheOutputLimit_GivesTemplateInvalid_D364()
    {
        // Arrange
        testData.SeedText(
            new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html),
            $"{{% for i in (1..500) %}}{new string('x', 1000)}{{% endfor %}}{{% render '{PartialName}' %}}");
        SeedPartial($"{{% for i in (1..501) %}}{new string('y', 1000)}{{% endfor %}}", "en", TemplatePartKind.Html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal("render 422", outcome);
    }

    [Theory]
    [InlineData("{% render '{P}.html' %}")]
    [InlineData("{% render 'x/{P}' %}")]
    public async Task RenderAsync_PartialNameThatIsNotValid_ReadsNoPartial(string body)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), WithPartialName(body));

        // Act
        await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        await testData.Store.DidNotReceive().FindAsync(
            Arg.Is<TemplateLookup>(lookup => lookup.Type == TemplatePartials.Type && lookup.Part.Contains(PartialName)), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(PartialLanguageRows))]
    public async Task RenderAsync_LanguageOfTheRequest_RendersThePartialOfTheLanguageOrOfTheDefaultLanguage(string language, string expectedOutcome)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), $"{{% render '{PartialName}' %}}");
        testData.SeedText(new TemplateLookup(Type, "hu", Scope: null, Part, TemplatePartKind.Html), $"{{% render '{PartialName}' %}}");
        SeedPartial("[en]", "en", TemplatePartKind.Html);
        SeedPartial("[hu]", "hu", TemplatePartKind.Html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(language, TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal((language, expectedOutcome), (language, outcome));
    }

    [Fact]
    public async Task RenderAsync_RequestForALanguageWithNoBodyAndAPartialInThatLanguage_RendersThePartialOfTheLanguageOfTheBody_D577()
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), $"{{% render '{PartialName}' %}}");
        SeedPartial("[en]", "en", TemplatePartKind.Html);
        SeedPartial("[hu]", "hu", TemplatePartKind.Html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest("hu", TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal("[en]", outcome);
    }

    [Fact]
    public async Task RenderAsync_TextPartThatRendersAPartial_RendersTheTextPartial()
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.PlainText), $"{{% render '{PartialName}' %}}");
        SeedPartial("<p>{{ Name }}</p>", "en", TemplatePartKind.Html);
        SeedPartial("text {{ Name }}", "en", TemplatePartKind.PlainText);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(), LineOrderEmail.AnOrder("<b>Ann</b>"));

        // Assert
        Assert.Equal("text <b>Ann</b>", outcome);
    }

    [Fact]
    public async Task RenderAsync_PartialSavedWithANewVersion_RendersTheNewTextAtTheNextRender()
    {
        // Arrange
        const string firstText = "first";
        const string secondText = "second";
        var partial = new TemplateLookup(TemplatePartials.Type, "en", Scope: null, PartialName, TemplatePartKind.Html);
        var id = Guid.NewGuid().ToString();
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), $"{{% render '{PartialName}' %}}");

        // Act
        testData.SeedText(partial, firstText, new TemplateKey(id, 1));
        var first = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));
        testData.SeedText(partial, secondText, new TemplateKey(id, 1));
        var sameVersion = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));
        testData.SeedText(partial, secondText, new TemplateKey(id, 2));
        var newVersion = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal((firstText, firstText, secondText), (first, sameVersion, newVersion));
    }

    [Fact]
    public async Task RenderAsync_DraftThatRendersAPartial_RendersThePartialOfTheStore_D255()
    {
        // Arrange
        var lookup = new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html);
        SeedPartial("<main>{{ content | raw }}</main>", "en", TemplatePartKind.Html);
        var draft = $"{{% capture content %}}<p>{{{{ Name }}}}</p>{{% endcapture %}}{{% render '{PartialName}', content: content %}}";

        // Act
        var rendered = await testData.LineEngine.RenderAsync(lookup, draft, LineOrderEmail.AnOrder("<b>Ann</b>"), Ct);

        // Assert
        Assert.Equal("<main><p>&lt;b&gt;Ann&lt;/b&gt;</p></main>", rendered.Value);
    }

    [Fact]
    public async Task RenderAsync_DraftWithAnIncludeTag_GivesTemplateInvalid_D390()
    {
        // Arrange
        var lookup = new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html);
        SeedPartial("<i>{{ Name }}</i>", "en", TemplatePartKind.Html);
        var draft = $"{{% include '{PartialName}' with Name %}}"; // include is not a tag of the engine

        // Act
        var rendered = await testData.LineEngine.RenderAsync(lookup, draft, LineOrderEmail.AnOrder("Ann"), Ct);

        // Assert
        Assert.Equal(FailureTypes.TemplateInvalid, rendered.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(PartialCompanyRows))]
    public async Task RenderAsync_RequestOfACompany_RendersThePartialOfTheFolderOfTheCompany_D363(string row, string? company, string expectedOutcome)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseEmbeddedTemplates(typeof(LiquidTemplateTestData).Assembly, LiquidTemplateTestData.Prefix)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        var body = new TemplateRequest(new MessageType("Framed"), "en", company, "body", TemplatePartKind.Html);

        // Act
        var outcome = await OutcomeOfAsync(engine, body, APayload());

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Theory]
    [MemberData(nameof(PartialTenantRows))]
    public async Task RenderAsync_EngineOfATenant_RendersThePartialOfTheStoreOfTheTenantOrOfTheSharedStore(string row, bool tenantHasThePartial, string expectedOutcome)
    {
        // Arrange
        var frame = new TemplateLookup(TemplatePartials.Type, "en", Scope: null, "frame", TemplatePartKind.Html);
        var sharedStore = AStoreWith(new()
        {
            [new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html)] = "<p>{% render 'frame' %}</p>",
            [frame] = "shared frame",
        });
        var tenantStore = AStoreWith(tenantHasThePartial ? new() { [frame] = "tenant frame" } : new());
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseTemplateStore(_ => sharedStore)
            .UseTenantTemplateStore((_, _) => tenantStore)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(TenantKey.For(new TenantId("t1")));

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Fact]
    public async Task PrepareAsync_TwoStoresWithTheSameKeyAndOtherTexts_GivesTwoTemplates()
    {
        // Arrange
        var key = FixedKeyTemplateStores.ANewKey();
        var tenantStore = FixedKeyTemplateStores.With(new() { [ABodyLookup("hu")] = new TemplateSource(key, "Tenant") });
        var sharedStore = FixedKeyTemplateStores.With(new() { [ABodyLookup("en")] = new TemplateSource(key, "Shared") });
        await using var provider = AProviderWith(sharedStore, (_, _) => tenantStore, LiquidTemplates.Engine);
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(TenantKey.For(new TenantId("t1")));
        var ofTheTenant = await OutcomeOfAsync(engine, ARequest("hu", TemplatePartKind.Html), APayload());

        // Act
        var ofTheSharedStore = await OutcomeOfAsync(engine, ARequest("en", TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal(("Tenant", "Shared"), (ofTheTenant, ofTheSharedStore));
    }

    [Fact]
    public async Task RenderAsync_TwoStoresWithTheSameKeyOfAPartialAndOtherTexts_RendersTwoPartials()
    {
        // Arrange
        var partialKey = FixedKeyTemplateStores.ANewKey();
        var sharedStore = FixedKeyTemplateStores.With(new()
        {
            [ABodyLookup("hu")] = new TemplateSource(FixedKeyTemplateStores.ANewKey(), "{% render 'frame' %}"),
            [ABodyLookup("en")] = new TemplateSource(FixedKeyTemplateStores.ANewKey(), "{% render 'frame' %}"),
            [APartialLookup("frame", "en")] = new TemplateSource(partialKey, "shared frame"),
        });
        var tenantStore = FixedKeyTemplateStores.With(new() { [APartialLookup("frame", "hu")] = new TemplateSource(partialKey, "tenant frame") });
        await using var provider = AProviderWith(sharedStore, (_, _) => tenantStore, LiquidTemplates.Engine);
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(TenantKey.For(new TenantId("t1")));
        var ofTheTenant = await OutcomeOfAsync(engine, ARequest("hu", TemplatePartKind.Html), APayload());

        // Act
        var ofTheSharedStore = await OutcomeOfAsync(engine, ARequest("en", TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal(("tenant frame", "shared frame"), (ofTheTenant, ofTheSharedStore));
    }

    [Theory]
    [InlineData(1024, "A first")]
    [InlineData(1025, "A second")]
    public async Task PrepareAsync_Entry1025OfOneStore_ClearsTheCacheOfThatStoreOnly(int entries, string expectedOfA)
    {
        // Arrange
        var key = FixedKeyTemplateStores.ANewKey();
        var sourcesOfA = new Dictionary<TemplateLookup, TemplateSource> { [ABodyLookup("en")] = new(key, "A first") };
        var sourcesOfB = new Dictionary<TemplateLookup, TemplateSource> { [ABodyLookup("en")] = new(key, "B first") };
        var storeOfA = FixedKeyTemplateStores.With(sourcesOfA);
        var storeOfB = FixedKeyTemplateStores.With(sourcesOfB);
        var a = TenantKey.For(new TenantId("a"));
        await using var provider = AProviderWith(FixedKeyTemplateStores.With([]), (_, key) => key == a ? storeOfA : storeOfB, LiquidTemplates.Engine);
        await using var scope = provider.CreateAsyncScope();
        var engineOfA = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(a);
        var engineOfB = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(TenantKey.For(new TenantId("b")));
        await engineOfA.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        await engineOfB.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        sourcesOfA[ABodyLookup("en")] = new(key, "A second");
        sourcesOfB[ABodyLookup("en")] = new(key, "B second");
        await PrepareOtherPartsAsync(engineOfA, sourcesOfA, entries - 1);

        // Act
        var ofA = await OutcomeOfAsync(engineOfA, ARequest(kind: TemplatePartKind.Html), APayload());
        var ofB = await OutcomeOfAsync(engineOfB, ARequest(kind: TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal((expectedOfA, "B first"), (ofA, ofB));
    }

    [Theory]
    [InlineData(1024, "first")]
    [InlineData(1025, "second")]
    public async Task RenderAsync_Partial1025OfTheOptions_ClearsTheCacheOfThePartials(int partials, string expectedOfTheFirstPartial)
    {
        // Arrange
        string[] names = [.. Enumerable.Range(1, partials).Select(static number => $"p{number}")];
        var firstKey = FixedKeyTemplateStores.ANewKey();
        var sources = names[1..].ToDictionary(static name => APartialLookup(name, "en"), static _ => new TemplateSource(FixedKeyTemplateStores.ANewKey(), string.Empty));
        sources[APartialLookup("p1", "en")] = new(firstKey, "first");
        sources[ABodyLookup("en")] = new(FixedKeyTemplateStores.ANewKey(), string.Concat(names.Select(static name => $"{{% render '{name}' %}}")));
        sources[ABodyLookup("en") with { Part = "check" }] = new(FixedKeyTemplateStores.ANewKey(), "{% render 'p1' %}");
        await using var provider = AProviderWith(FixedKeyTemplateStores.With(sources), tenantStore: null, LiquidTemplates.EngineWith(typeof(OrderEmail).Assembly));
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());
        sources[APartialLookup("p1", "en")] = new(firstKey, "second");

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html) with { Part = "check" }, APayload());

        // Assert
        Assert.Equal(expectedOfTheFirstPartial, outcome);
    }

    [Theory]
    [InlineData(2, "First changed")]
    [InlineData(3, "First")]
    public async Task PrepareAsync_ThirdVersionOfATemplate_ClearsTheCacheAtMaxEntries_D500(int maxEntries, string expectedOfTheFirstVersion)
    {
        // Arrange
        var id = Guid.NewGuid().ToString();
        var sources = new Dictionary<TemplateLookup, TemplateSource> { [ABodyLookup("en")] = new(new(id, 1), "First") };
        await using var provider = AProviderWith(FixedKeyTemplateStores.With(sources), tenantStore: null, LiquidTemplates.Engine, maxEntries);
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        await engine.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        sources[ABodyLookup("en")] = new(new(id, 2), "Second");
        await engine.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        sources[ABodyLookup("en")] = new(new(id, 3), "Third");
        await engine.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        sources[ABodyLookup("en")] = new(new(id, 1), "First changed"); // a parse shows the changed text of the first version

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal(expectedOfTheFirstVersion, outcome);
    }

    [Theory]
    [InlineData(2, "second")]
    [InlineData(3, "first")]
    public async Task RenderAsync_ThirdPartialOfTheOptions_ClearsTheCacheOfThePartialsAtMaxEntries_D500(int maxEntries, string expectedOfTheFirstPartial)
    {
        // Arrange
        var firstKey = FixedKeyTemplateStores.ANewKey();
        var sources = new Dictionary<TemplateLookup, TemplateSource>
        {
            [APartialLookup("p1", "en")] = new(firstKey, "first"),
            [APartialLookup("p2", "en")] = new(FixedKeyTemplateStores.ANewKey(), string.Empty),
            [APartialLookup("p3", "en")] = new(FixedKeyTemplateStores.ANewKey(), string.Empty),
            [ABodyLookup("en")] = new(FixedKeyTemplateStores.ANewKey(), "{% render 'p1' %}{% render 'p2' %}{% render 'p3' %}"),
            [ABodyLookup("en") with { Part = "check" }] = new(FixedKeyTemplateStores.ANewKey(), "{% render 'p1' %}"),
        };
        await using var provider = AProviderWith(
            FixedKeyTemplateStores.With(sources), tenantStore: null, LiquidTemplates.EngineWith(typeof(OrderEmail).Assembly), maxEntries);
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());
        sources[APartialLookup("p1", "en")] = new(firstKey, "second"); // a parse shows the changed text of the first partial

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html) with { Part = "check" }, APayload());

        // Assert
        Assert.Equal(expectedOfTheFirstPartial, outcome);
    }

    [Fact]
    public async Task RenderAsync_SecondHostWithALowerLimitOnTheSameFactory_UsesAPartialCacheOfItsOwnLimit_D504()
    {
        // Arrange
        var factory = LiquidTemplates.EngineWith(typeof(OrderEmail).Assembly);
        await using var firstHost = AProviderWith(FixedKeyTemplateStores.With([]), tenantStore: null, factory, maxEntries: 3);
        await using var firstScope = firstHost.CreateAsyncScope();
        firstScope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>(); // the factory makes the Fluid options of the limit 3 first
        var firstKey = FixedKeyTemplateStores.ANewKey();
        var sources = new Dictionary<TemplateLookup, TemplateSource>
        {
            [APartialLookup("p1", "en")] = new(firstKey, "first"),
            [APartialLookup("p2", "en")] = new(FixedKeyTemplateStores.ANewKey(), string.Empty),
            [APartialLookup("p3", "en")] = new(FixedKeyTemplateStores.ANewKey(), string.Empty),
            [ABodyLookup("en")] = new(FixedKeyTemplateStores.ANewKey(), "{% render 'p1' %}{% render 'p2' %}{% render 'p3' %}"),
            [ABodyLookup("en") with { Part = "check" }] = new(FixedKeyTemplateStores.ANewKey(), "{% render 'p1' %}"),
        };
        await using var provider = AProviderWith(FixedKeyTemplateStores.With(sources), tenantStore: null, factory, maxEntries: 2);
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());
        sources[APartialLookup("p1", "en")] = new(firstKey, "second"); // a parse shows the changed text of the first partial

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html) with { Part = "check" }, APayload());

        // Assert
        Assert.Equal("second", outcome); // the cache of the limit 2 cleared itself at the third partial, and the cache of the limit 3 of the first host does not
    }

    [Fact]
    public async Task RenderAsync_StoreErrorOfAPartial_GivesTheErrorOfTheStore()
    {
        // Arrange
        var store = AStoreWith(new() { [new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html)] = "<p>{% render 'frame' %}</p>" });
        store.FindAsync(Arg.Is<TemplateLookup>(static lookup => lookup.Type == TemplatePartials.Type), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<TemplateSource?>.ForFailure(new Failure(FailureTypes.Unavailable))));
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseTemplateStore(_ => store)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload());

        // Assert
        Assert.Equal("render 503", outcome);
    }

    [Fact]
    public async Task RenderAsync_StoreThatThrowsForAPartial_GivesTheExceptionToTheCaller_D385()
    {
        // Arrange
        var store = AStoreWith(new() { [new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html)] = "<p>{% render 'frame' %}</p>" });
        store.FindAsync(Arg.Is<TemplateLookup>(static lookup => lookup.Type == TemplatePartials.Type), Arg.Any<CancellationToken>())
            .Returns<ValueTask<FailureOr<TemplateSource?>>>(static _ => throw new IOException("The read of the store failed."));
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseTemplateStore(_ => store)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();

        // Act
        var exception = await Record.ExceptionAsync(() => OutcomeOfAsync(engine, ARequest(kind: TemplatePartKind.Html), APayload()));

        // Assert
        Assert.IsType<IOException>(exception);
    }

    private static ITemplateStore AStoreWith(Dictionary<TemplateLookup, string> texts)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, default).ReturnsForAnyArgs(call => ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(
            texts.TryGetValue(call.ArgAt<TemplateLookup>(0), out var text) ? new TemplateSource(new TemplateKey(Guid.NewGuid().ToString(), 0), text) : null)));
        return store;
    }

    private TemplateLookup ABodyLookup(string language) => new(Type, language, Scope: null, Part, TemplatePartKind.Html);

    private static TemplateLookup APartialLookup(string name, string language) =>
        new(TemplatePartials.Type, language, Scope: null, name, TemplatePartKind.Html);

    private static ServiceProvider AProviderWith(
        ITemplateStore sharedStore, Func<IServiceProvider, TenantKey, ITemplateStore>? tenantStore, ITemplateEngineFactory engine, int? maxEntries = null)
    {
        var services = TestHost.CreateServices(configuration: maxEntries is { } limit
            ? new Dictionary<string, string?> { ["MsgHatch:TemplateCache:MaxEntries"] = limit.ToString(CultureInfo.InvariantCulture) }
            : null);
        var builder = services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseTemplateStore(_ => sharedStore);
        if (tenantStore is not null)
        {
            builder.UseTenantTemplateStore(tenantStore);
        }

        builder.AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(p => p.AsEmail("OrderEmail", engine)));
        return services.Build();
    }

    /// <summary>Seeds an html part with a key of its own for each count, and prepares each one, so each one is an entry of the cache of the store.</summary>
    private async Task PrepareOtherPartsAsync(ITemplateEngine<OrderEmail> engine, Dictionary<TemplateLookup, TemplateSource> sources, int count)
    {
        foreach (var part in Enumerable.Range(1, count).Select(static number => $"part{number}"))
        {
            sources[ABodyLookup("en") with { Part = part }] = new(FixedKeyTemplateStores.ANewKey(), part);
            await engine.PrepareAsync(ARequest(kind: TemplatePartKind.Html) with { Part = part }, Ct);
        }
    }

    private string WithPartialName(string text) => text.Replace("{P}", PartialName, StringComparison.Ordinal);

    private void SeedPartial(string text, string language, TemplatePartKind kind) =>
        testData.SeedText(new TemplateLookup(TemplatePartials.Type, language, Scope: null, PartialName, kind), WithPartialName(text));
}
