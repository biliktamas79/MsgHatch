using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using OrderEmail = MsgHatch.Templates.Tests.Unit.TestTypes.OrderEmail;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;
using OrderEmailLoader = MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestOrderLoader;

namespace MsgHatch.Templates.Liquid.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables();

    [Fact]
    public async Task AsEmail_LiquidEngineOfTheReadme_BuildsTheServices()
    {
        // Arrange
        var services = TestHost.CreateServices();

        // Act
        services.AddMsgHatch().UseInMemoryStores().UseTestTemplates()
            .AddTestEvent(m => m
                #region readme:email
                .WithPayload<OrderEmail, OrderEmailLoader>(p => p.AsEmail("OrderEmail", LiquidTemplates.Engine))
                #endregion
            );
        await using var provider = services.Build();

        // Assert
        await using var scope = provider.CreateAsyncScope();
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(new MessageType("TestEvent"), Ct);
        Assert.Equal(
            ["subject PlainText liquid", "body Html liquid", "body PlainText liquid"],
            parts.Value.Select(static part => $"{part.Part.Name} {part.Part.Kind} {string.Join(",", part.Engines)}"));
    }

    [Fact]
    public async Task RenderAsync_BodyAndLayoutOfTheReadme_RendersTheBodyInTheLayoutAndEncodesEachValueOneTime()
    {
        // Arrange
        var store = Substitute.For<ITemplateStore>();
        var texts = new Dictionary<TemplateLookup, string>
        {
            [new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "body", TemplatePartKind.Html)] = ReadmeCheck.ReadSnippetFile("body.liquid"),
            [new TemplateLookup(TemplatePartials.Type, "en", Scope: null, "layout", TemplatePartKind.Html)] = ReadmeCheck.ReadSnippetFile("layout.liquid"),
        };
        store.FindAsync(Arg.Any<TemplateLookup>(), Arg.Any<CancellationToken>()).Returns(call => ValueTask.FromResult(ErrorOr<TemplateSource?>.ForValue(
            texts.TryGetValue(call.ArgAt<TemplateLookup>(0), out var text) ? new TemplateSource(new TemplateKey(Guid.NewGuid().ToString(), 0), text) : null)));
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.DefaultLanguage = "en").UseTemplateStore(_ => store)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, OrderEmailLoader>(static p => p.AsEmail("OrderEmail", LiquidTemplates.Engine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ITemplateEngine<OrderEmail>>();
        var payload = new OrderEmail("<b>Ann</b>", 1, 2m, new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var template = await engine.PrepareAsync(new TemplateRequest(new MessageType("TestEvent"), "en", Scope: null, "body", TemplatePartKind.Html), Ct);
        var rendered = await template.Value.RenderAsync(payload, CultureInfo.GetCultureInfo("en"), Ct);

        // Assert
        Assert.Equal(
            "<html>\n<body>\n<p>Hello &lt;b&gt;Ann&lt;/b&gt;, your order is on its way.</p>\n<p>Contoso, 1 Main Street</p>\n</body>\n</html>\n\n",
            rendered.Value.ReplaceLineEndings("\n"));
    }
}
