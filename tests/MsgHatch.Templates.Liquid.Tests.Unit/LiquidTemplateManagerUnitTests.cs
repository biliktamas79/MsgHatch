using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Liquid.Tests.Unit.TestTypes;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Liquid.Tests.Unit;

/// <summary>
/// The template manager with the Liquid engine of an email registration (D219, D222): a save checks the text with the
/// tree walk of the Liquid engine, and writes only a text that passes.
/// </summary>
public sealed class LiquidTemplateManagerUnitTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("<p>{{ Name | upcse }}</p>", 422)]
    [InlineData("<p>{% render 'Footer' %}</p>", null)]
    [InlineData("<p>{% render 'Footer.html' %}</p>", 422)]
    [InlineData("<p>{% include 'Footer' with Name %}</p>", 422)]
    [InlineData("<p>{{ Name ", 422)]
    [InlineData("<p>{{ Name | upcase }}</p>", null)]
    public async Task SaveTemplateAsync_LiquidHtmlBody_GivesTheRuleOfTheCheckAndWritesOnlyAValidText(string html, int? expectedCode)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseFileTemplates(_root)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var lookup = new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "body", TemplatePartKind.Html);

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<ITemplateCommands>().SaveTemplateAsync(lookup, html, 0, Ct);

        // Assert
        Assert.Equal((expectedCode, expectedCode is null), (result.Failure?.Type.Code, File.Exists(Path.Combine(_root, "TestEvent.en.body.html"))));
    }

    [Theory]
    [InlineData("a valid text", "<p>{{ Name | upcase }}</p>", 0, null, null)]
    [InlineData("a filter with no name", "<p>a</p>\n\n<p>{{ Name | }}</p>", 1, 3, 13)]
    [InlineData("an if with no endif", "<p>a</p>\n<p>{% if Name %}", 1, 2, 17)]
    [InlineData("an endif with no if", "ab\ncd {% endif %}", 1, 2, 12)]
    [InlineData("a liquid tag", "<p>{% liquid echo Name %}</p>", 1, null, null)]
    [InlineData("an unknown filter", "<p>{{ Name | upcse }}</p>", 1, null, null)]
    public async Task CheckTemplateAsync_LiquidHtmlBody_GivesTheLineAndTheColumnOfAParseErrorOfFluid(
        string row, string html, int expectedIssues, int? expectedLine, int? expectedColumn)
    {
        // Arrange
        await using var provider = ALiquidHost();
        await using var scope = provider.CreateAsyncScope();
        var lookup = new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "body", TemplatePartKind.Html);

        // Act
        var issues = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().CheckTemplateAsync(lookup, html, Ct);

        // Assert
        var issue = issues.Value.Count > 0 ? issues.Value[0] : null;
        Assert.Equal((row, expectedIssues, expectedLine, expectedColumn), (row, issues.Value.Count, issue?.Line, issue?.Column));
    }

    [Theory]
    [InlineData("a layout with a captured body", "<main>{{ content | raw }}</main>", null)]
    [InlineData("a parse error", "<main>{{ content </main>", 422)]
    [InlineData("an unknown filter", "<main>{{ content | upcse }}</main>", 422)]
    [InlineData("a partial name with a dot", "<main>{% render 'footer.html' %}</main>", 422)]
    public async Task SaveTemplateAsync_Partial_GivesTheRuleOfTheCheckOfTheLiquidEngineAndWritesOnlyAValidText_D365(string row, string html, int? expectedCode)
    {
        // Arrange
        await using var provider = ALiquidHost();
        await using var scope = provider.CreateAsyncScope();
        var partial = new TemplateLookup(TemplatePartials.Type, "en", Scope: null, "layout", TemplatePartKind.Html);

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<ITemplateCommands>().SaveTemplateAsync(partial, html, 0, Ct);

        // Assert
        Assert.Equal(
            (row, expectedCode, expectedCode is null),
            (row, result.Failure?.Type.Code, File.Exists(Path.Combine(_root, "Partials.en.layout.html"))));
    }

    [Fact]
    public async Task CheckTemplateAsync_PartialInAHostWithTwoLiquidPayloadTypes_GivesOneIssue_D365()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseFileTemplates(_root)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)))
            .AddMessage("OtherTestEvent", 1, TestJsonContext.Default.OtherTestEvent, static m => m
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<LineOrderEmail, LineOrderLoader<OtherTestEvent>>(static p => p.AsEmail("LineOrder", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var partial = new TemplateLookup(TemplatePartials.Type, "en", Scope: null, "layout", TemplatePartKind.Html);

        // Act
        var issues = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().CheckTemplateAsync(partial, "<main>{{ content | upcse }}</main>", Ct);

        // Assert
        Assert.Single(issues.Value);
    }

    [Fact]
    public async Task PreviewTemplateAsync_DraftBodyThatRendersALayout_ShowsTheLayoutOfTheStore_D363()
    {
        // Arrange
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "Partials.en.layout.html"), "<main>{{ content | raw }}</main>", Ct);
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseFileTemplates(_root)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)
                .WithTemplateSample(new OrderEmail("<b>Ann</b>", 1, 2m, new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc)))));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var lookup = new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "body", TemplatePartKind.Html);
        const string draft = "{% capture content %}<p>{{ Name }}</p>{% endcapture %}{% render 'layout', content: content %}";

        // Act
        var previews = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().PreviewTemplateAsync(lookup, draft, Ct);

        // Assert
        Assert.Equal(["<main><p>&lt;b&gt;Ann&lt;/b&gt;</p></main>"], previews.Value.Select(static preview => preview.Text));
    }

    [Fact]
    public async Task GetTemplatePartsAsync_EmailWithLiquid_GivesTheThreeEmailPartsWithTheEngineLiquid()
    {
        // Arrange
        await using var provider = ALiquidHost();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(new MessageType("TestEvent"), Ct);

        // Assert
        Assert.Equal(
            ("liquid", "subject PlainText liquid; body Html liquid; body PlainText liquid"),
            (LiquidTemplates.Engine.Name, string.Join("; ", parts.Value.Select(static part => $"{part.Part.Name} {part.Part.Kind} {string.Join(",", part.Engines)}"))));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private ServiceProvider ALiquidHost()
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseFileTemplates(_root)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        return services.Build();
    }
}
