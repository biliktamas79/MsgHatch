using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Templates;
using MsgHatch.Templates.Liquid;
using MsgHatch.Templates.Liquid.Tests.Unit.TestTypes;
using MsgHatch.Templates.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Liquid.Tests.Unit;

/// <summary>
/// The Liquid engine: the use cases of the engine contract, and the rules that only this engine has: the parse at
/// prepare, the unknown names (D207), the model (D209), the render (D210), the unknown filters (D211), the cache of the
/// parsed templates, the lookups of D123 and D199 for one part (D214), and the partials (D363, D364). The engine class is
/// internal, so the test data builds it with <c>AsEmail</c> and <c>LiquidTemplates.Engine</c>.
/// </summary>
public sealed partial class LiquidTemplateEngineUnitTests(LiquidTemplateTestData testData)
    : TemplateEngineTestsBase<ITemplateEngine<OrderEmail>>(testData.Engine, testData), IClassFixture<LiquidTemplateTestData>
{
    public static TheoryData<string, string, string> PrepareRows => new()
    {
        { "an unclosed output", "Hello {{ Name ", "prepare 422" },
        { "an unclosed tag", "<p>{% if Note %}</p>", "prepare 422" },
        { "a filter with no name", "{{ Name | }}", "prepare 422" },
        { "valid Liquid", "Order {{ Name }}", "Order Client 1" },
    };

    public static TheoryData<string, string, string> RenderRows => new()
    {
        { "a loop over the lines", "{% for line in Lines %}[{{ line.Product }} x{{ line.Quantity }}]{% endfor %}", "[Pump x2][Valve x1]" },
        { "a property with a null value in a condition", "{% if Note %}note{% else %}no note{% endif %}[{{ Note }}]", "no note[]" },
        { "an unknown name", "{{ Nmae }}", "render 422" },
        { "a name in another case", "{{ name }}", "render 422" },
        { "an unknown member of a line", "{% for line in Lines %}{{ line.Prodcut }}{% endfor %}", "render 422" },
        { "a value in the html", "{{ Name }}", "&lt;b&gt;Ann&lt;/b&gt;" },
        { "the filter raw", "{{ Name | raw }}", "<b>Ann</b>" },
        { "an unknown filter", "{{ Name | upcse }}", "render 422" },
        { "a filter name in another case", "{{ Name | Upcase }}", "render 422" },
        { "an unknown filter in an assign tag", "{% assign x = Name | upcse %}{{ x }}", "render 422" },
        { "an unknown filter in a branch that does not run", "{% if Note %}{{ Note | upcse }}{% endif %}", "" },
        { "a known filter", "{{ Name | upcase }}", "&lt;B&gt;ANN&lt;/B&gt;" },
        { "a member of a type of the .NET runtime", "{{ Zone.Id }}", "render 422" },
        { "a member of a type in a namespace of the .NET runtime", "{{ Culture.Name }}", "render 422" },
        { "a member of a type of another assembly that the host did not add", "{{ Tenant.Value }}", "render 422" },
        { "a member of a value of a dictionary", "{{ NotesByAuthor.Ann.Text }}", "Deliver after 10." },
        { "a number format that .NET refuses in a filter", "{{ 1.5 | format_number: 'X' }}", "render 422" },
        { "the time of now in UTC", "{{ 'now' | date: '%Y-%m-%d %H:%M' }}", "2030-01-01 00:00" },
        { "a date with no time zone in UTC", "{{ '2030-06-01 10:00' | date: '%H:%M %z' }}", "10:00 &#x2B;0000" },
        { "a loop of 99,990 steps", "{% for i in (1..99990) %}{% endfor %}", "" },
        { "a loop of 200,000 steps", "{% for i in (1..200000) %}{% endfor %}", "render 422" },
        { "a render tag", "{% render 'Footer' %}", "render 422" },
        { "an include tag", "{% include 'Footer' %}", "prepare 422" },
        { "an include tag with with", "{% include 'Footer' with Name %}", "prepare 422" },
        { "an include tag in a branch that does not run", "{% if Note %}{% include 'Footer' with Name %}{% endif %}", "prepare 422" },
        { "an echo in a liquid tag", "{% liquid echo Name %}", "prepare 422" },
        { "an unknown filter in a liquid tag", "{% liquid echo Name | upcse %}", "prepare 422" },
        { "a render tag in a liquid tag", "{% liquid render 'Footer' %}", "prepare 422" },
        { "an empty liquid tag", "a{% liquid %}b", "prepare 422" },
        { "a liquid tag before an output", "a{% liquid echo Name %}{{ Name }}b", "prepare 422" },
        { "a liquid tag with a dash and no space", "a{%-liquid%}b", "prepare 422" },
        { "a liquid tag in a raw tag, which the check of the text also finds", "{% raw %}{% liquid %}{% endraw %}", "prepare 422" },
    };

    public static TheoryData<string, string, int?> CheckRows => new()
    {
        { "valid Liquid", "Order {{ Name }}", null },
        { "an unclosed output", "Hello {{ Name ", 422 },
        { "an unknown filter", "{{ Name | upcse }}", 422 },
        { "a filter name in another case", "{{ Name | Upcase }}", 422 },
        { "an unknown filter in an assign tag", "{% assign x = Name | upcse %}{{ x }}", 422 },
        { "an unknown filter in a branch that does not run", "{% if Note %}{{ Note | upcse }}{% endif %}", 422 },
        { "an unknown filter in a loop", "{% for line in Lines %}{{ line | nofilter }}{% endfor %}", 422 },
        { "an unknown filter after a known filter", "{{ Name | append: Note | upcse }}", 422 },
        { "an unknown filter in a capture tag", "{% capture c %}{{ Name | upcse }}{% endcapture %}{{ c }}", 422 },
        { "an unknown filter in an echo tag", "{% echo Name | upcse %}", 422 },
        { "a known filter", "{{ Name | upcase }}", null },
        { "the filter format_date", "{{ ShippedAt | format_date: 'G' }}", null },
        { "a render tag with a valid name, which the store need not have", "{% render 'Footer' %}", null },
        { "a render tag with a captured text", "{% capture c %}{{ Name }}{% endcapture %}{% render 'layout', content: c %}", null },
        { "a render tag with a dot in the name", "{% render 'Footer.html' %}", 422 },
        { "a render tag with a slash in the name", "{% render 'shared/Footer' %}", 422 },
        { "a render tag with a name that starts with a digit", "{% render '1Footer' %}", 422 },
        { "a render tag with an empty name", "{% render '' %}", 422 },
        { "a render tag with a name from a variable", "{% assign n = 'Footer' %}{% render n %}", 422 },
        { "a render tag with a bad name in a branch that does not run", "{% if Note %}{% render 'a.b' %}{% endif %}", 422 },
        { "an include tag", "{% include 'Footer' %}", 422 },
        { "an include tag with with", "{% include 'Footer' with Name %}", 422 },
        { "an include tag with for", "{% include 'Footer' for Lines %}", 422 },
        { "an include tag with a name from a variable", "{% assign n = 'Footer' %}{% include n with Name %}", 422 },
        { "an unknown name, found at render", "{{ Nmae }}", null },
        { "an echo in a liquid tag", "{% liquid echo Name %}", 422 },
        { "an empty liquid tag", "a{% liquid %}b", 422 },
        { "an unknown filter in a liquid tag", "{% liquid echo Name | upcse %}", 422 },
        { "a render tag in a liquid tag", "{% liquid render 'Footer' %}", 422 },
        { "a variable with the name liquid", "{% assign liquid = Name %}{{ liquid }}", null },
        { "a loop of 200,000 steps, found at render", "{% for i in (1..200000) %}{% endfor %}", null },
    };

    public static TheoryData<string, string?, string> CompanyRows => new()
    {
        { "the company 42 with a folder", "42", "Company 42 Client 1|<p>Company 42 Client 1</p>" },
        { "a company with no folder", "acme", "Default Client 1|<p>Default Client 1</p>" },
        { "no company", null, "Default Client 1|<p>Default Client 1</p>" },
    };

    [Theory]
    [InlineData(999, "999000 characters")]
    [InlineData(1000, "1000000 characters")]
    [InlineData(1001, "render 422")]
    public async Task RenderAsync_LoopOf1000CharactersEachTime_GivesTheRuleOfTheOutputLimit_D361(int times, string expectedOutcome)
    {
        // Arrange
        var html = $"{{% for i in (1..{times}) %}}{new string('x', 1000)}{{% endfor %}}";
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal(expectedOutcome, LengthOfALongOutcome(outcome));
    }

    [Theory]
    [InlineData(1000, "")]
    [InlineData(1001, "render 422")]
    public async Task RenderAsync_CaptureOf1000CharactersEachTimeThatIsNotWritten_GivesTheRuleOfTheOutputLimit_D361(int times, string expectedOutcome)
    {
        // Arrange
        var html = $"{{% capture c %}}{{% for i in (1..{times}) %}}{new string('x', 1000)}{{% endfor %}}{{% endcapture %}}";
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal(expectedOutcome, outcome);
    }

    [Theory]
    [InlineData(99, "990000")]
    [InlineData(100, "1000000")]
    [InlineData(101, "render 422")]
    public async Task RenderAsync_AssignOfAnEscapedTextOf10000CharactersEachTime_GivesTheRuleOfTheValueLimit_D386(int times, string expectedOutcome)
    {
        // Arrange
        var html = $"{{% assign s = '' %}}{{% for i in (1..{times}) %}}{{% assign s = s | append: '{new string('<', 2500)}' %}}{{% endfor %}}"
            + "{% assign escaped = s | escape %}{{ escaped | size }}";
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("Ann"));

        // Assert
        Assert.Equal(expectedOutcome, outcome);
    }

    [Fact]
    public async Task RenderAsync_CancelledToken_StopsTheRender_D386()
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), "{% for i in (1..1000) %}x{% endfor %}");
        var template = await testData.LineEngine.PrepareAsync(ARequest(kind: TemplatePartKind.Html), Ct);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancelled.CancelAsync();

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await template.Value.RenderAsync(LineOrderEmail.AnOrder("Ann"), CultureInfo.GetCultureInfo("en"), cancelled.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    [Theory]
    [MemberData(nameof(PrepareRows))]
    public async Task PrepareAsync_TextOfAPart_GivesTheRuleOfTheParse(string row, string text, string expectedOutcome)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.PlainText), text);

        // Act
        var outcome = await OutcomeOfAsync(Engine, ARequest(), APayload());

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Theory]
    [MemberData(nameof(RenderRows))]
    public async Task RenderAsync_LiquidInAnHtmlPart_GivesTheRuleOfTheRender(string row, string html, string expectedOutcome)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), html);

        // Act
        var outcome = await OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder("<b>Ann</b>"));

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Theory]
    [MemberData(nameof(CheckRows))]
    public async Task CheckAsync_LiquidInAnHtmlPart_GivesTheRuleOfTheCheck(string row, string html, int? expectedCode)
    {
        // Act
        var issues = await Engine.CheckAsync(ALookup(TemplatePartKind.Html), html, Ct);

        // Assert
        Assert.Equal((row, expectedCode is null ? 0 : 1), (row, issues.Value.Count));
        await testData.Store.DidNotReceive().FindAsync(Arg.Is<TemplateLookup>(lookup => lookup.Type == Type), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("<p>{{ Failing }}</p>", typeof(InvalidOperationException))]
    [InlineData("<p>{{ NoteNumber }}</p>", typeof(FormatException))]
    public async Task RenderAsync_TemplateThatReadsFailingPayloadCode_GivesTheExceptionToTheCaller(string html, Type expectedException)
    {
        // Arrange
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.Html), html);

        // Act
        var exception = await Record.ExceptionAsync(() =>
            OutcomeOfAsync(testData.LineEngine, ARequest(kind: TemplatePartKind.Html), LineOrderEmail.AnOrder()));

        // Assert
        Assert.IsType(expectedException, exception);
    }

    [Fact]
    public async Task PrepareAsync_SourceWithTheKeyOfAParsedTemplate_UsesTheParsedTemplateUntilTheVersionChanges()
    {
        // Arrange
        const string firstText = "first";
        const string secondText = "second";
        var lookup = new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.PlainText);
        var id = Guid.NewGuid().ToString();

        // Act
        testData.SeedText(lookup, firstText, new TemplateKey(id, 1));
        var first = await OutcomeOfAsync(Engine, ARequest(), APayload());
        testData.SeedText(lookup, secondText, new TemplateKey(id, 1));
        var sameVersion = await OutcomeOfAsync(Engine, ARequest(), APayload());
        testData.SeedText(lookup, secondText, new TemplateKey(id, 2));
        var newVersion = await OutcomeOfAsync(Engine, ARequest(), APayload());

        // Assert
        Assert.Equal((firstText, firstText, secondText), (first, sameVersion, newVersion));
        await testData.Store.Received(3).FindAsync(lookup, Ct);
    }

    [Fact]
    public async Task PrepareAsync_LanguageWithNoTemplate_TakesTheTemplateOfTheDefaultLanguage()
    {
        // Arrange
        const string englishText = "English";
        testData.SeedText(new TemplateLookup(Type, "en", Scope: null, Part, TemplatePartKind.PlainText), englishText);

        // Act
        var outcome = await OutcomeOfAsync(Engine, ARequest("hu"), APayload());

        // Assert
        Assert.Equal(englishText, outcome);
        await testData.Store.Received(1).FindAsync(ALookup() with { Language = "hu" }, Ct);
        await testData.Store.Received(1).FindAsync(ALookup(), Ct);
    }

    [Theory]
    [MemberData(nameof(CompanyRows))]
    public async Task PrepareAsync_RequestOfACompany_TakesTheTemplateOfTheFolderOfTheCompany(string row, string? company, string expectedOutcome)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseEmbeddedTemplates(typeof(LiquidTemplateTestData).Assembly, LiquidTemplateTestData.Prefix)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        var subject = new TemplateRequest(new MessageType("Company"), "en", company, "subject", TemplatePartKind.PlainText);

        // Act
        var outcome = $"{await OutcomeOfAsync(engine, subject, APayload())}|{await OutcomeOfAsync(engine, subject with { Part = "body", Kind = TemplatePartKind.Html }, APayload())}";

        // Assert
        Assert.Equal((row, expectedOutcome), (row, outcome));
    }

    [Fact]
    public async Task PrepareAsync_EngineOfATenant_TakesTheTemplateFromTheTemplateStoreOfTheTenant()
    {
        // Arrange
        const string tenantText = "Tenant text";
        var sharedStore = AStoreWithTheText("Shared text");
        var tenantStore = AStoreWithTheText(tenantText);
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseTemplateStore(_ => sharedStore)
            .UseTenantTemplateStore((_, _) => tenantStore)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(TenantKey.For(new TenantId("t1")));

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(), APayload());

        // Assert
        Assert.Equal(tenantText, outcome);
        await tenantStore.Received(1).FindAsync(ALookup(), Ct);
        await sharedStore.DidNotReceiveWithAnyArgs().FindAsync(default, Ct);
    }

    [Fact]
    public async Task RenderAsync_EngineWithTheAssemblyOfAMemberType_ReadsTheMembersOfTheType_D385()
    {
        // Arrange
        var store = AStoreWithTheText("{{ Tenant.Value }}");
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en")
            .UseTemplateStore(_ => store)
            .AddMessage("OtherTestEvent", 1, TestJsonContext.Default.OtherTestEvent, static m => m
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<LineOrderEmail, LineOrderLoader<OtherTestEvent>>(static p => p.AsEmail("LineOrder", LiquidTemplates.EngineWith(typeof(TenantId).Assembly))));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<LineOrderEmail>>();

        // Act
        var outcome = await OutcomeOfAsync(engine, ARequest(), LineOrderEmail.AnOrder());

        // Assert
        Assert.Equal("north", outcome);
    }

    private static ITemplateStore AStoreWithTheText(string text)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(
            new TemplateSource(new TemplateKey(Guid.NewGuid().ToString(), 0), text))));
        return store;
    }

    /// <summary>Gives the length of an outcome of more than 100 characters, so a failure does not print a million characters.</summary>
    private static string LengthOfALongOutcome(string outcome) => outcome.Length > 100 ? $"{outcome.Length} characters" : outcome;

    private static async Task<string> OutcomeOfAsync<TPayload>(ITemplateEngine<TPayload> engine, TemplateRequest request, TPayload payload)
    {
        var template = await engine.PrepareAsync(request, Ct);
        if (template.IsFailure)
        {
            return $"prepare {template.Failure.Type.Code}";
        }

        var rendered = await template.Value.RenderAsync(payload, CultureInfo.GetCultureInfo(request.Language), Ct);
        return rendered.IsFailure ? $"render {rendered.Failure.Type.Code}" : rendered.Value;
    }
}
