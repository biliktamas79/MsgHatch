using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.AdminUI.Blazor;
using MsgHatch.Templates.Management;
using NSubstitute;

namespace MsgHatch.Templates.Liquid.AdminUI.Blazor.Tests.Unit;

public sealed class LiquidTemplateEditorUnitTests : BunitContext
{
    private const string _openOutputMessage = "Each {{ must have a closing }}. This {{ has none.";
    private const string _openTagMessage = "Each {% must have a closing %}. This {% has none.";
    private const string _liquidTagMessage = "A template must not have a {% liquid %} tag, because the Liquid engine refuses each liquid tag.";

    private static readonly TemplateLookup _lookup = new(new MessageType("Requests"), "en", null, "body", TemplatePartKind.Html);
    private static readonly TemplateLookup _subject = new(new MessageType("Requests"), "en", null, "subject", TemplatePartKind.PlainText);
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly ITemplateQueries _queries = Substitute.For<ITemplateQueries>();

    public LiquidTemplateEditorUnitTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddKeyedSingleton(TenantKey.None, _queries);
        GivenCheck([]);
    }

    public static TheoryData<string, string[]> SpanRows => new()
    {
        { "Hello", ["liquid-text:Hello"] },
        { "{ a } % b }", ["liquid-text:{ a } % b }"] },
        { "a{{ x }}b", ["liquid-text:a", "liquid-delimiter:{{", "liquid-code: x ", "liquid-delimiter:}}", "liquid-text:b"] },
        { "{{- x -}}", ["liquid-delimiter:{{-", "liquid-code: x ", "liquid-delimiter:-}}"] },
        { "{% if x %}", ["liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:if", "liquid-code: x ", "liquid-delimiter:%}"] },
        { "{%- endif -%}", ["liquid-delimiter:{%-", "liquid-code: ", "liquid-tagname:endif", "liquid-code: ", "liquid-delimiter:-%}"] },
        { "{{ x | upcase }}", ["liquid-delimiter:{{", "liquid-code: x | ", "liquid-filtername:upcase", "liquid-code: ", "liquid-delimiter:}}"] },
        { "{{ 'a}}' }}", ["liquid-delimiter:{{", "liquid-code: ", "liquid-quoted:'a}}'", "liquid-code: ", "liquid-delimiter:}}"] },
        { "{{ \"b\" }}", ["liquid-delimiter:{{", "liquid-code: ", "liquid-quoted:\"b\"", "liquid-code: ", "liquid-delimiter:}}"] },
        { "{{ 42 | plus: 1.5 }}", ["liquid-delimiter:{{", "liquid-code: ", "liquid-number:42", "liquid-code: | ", "liquid-filtername:plus", "liquid-code:: ", "liquid-number:1.5", "liquid-code: ", "liquid-delimiter:}}"] },
        {
            "{% comment %}x{{ y }}{% endcomment %}",
            ["liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:comment", "liquid-code: ", "liquid-delimiter:%}", "liquid-comment:x{{ y }}", "liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:endcomment", "liquid-code: ", "liquid-delimiter:%}"]
        },
        {
            "{% raw %}{{ x }}{% endraw %}",
            ["liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:raw", "liquid-code: ", "liquid-delimiter:%}", "liquid-raw:{{ x }}", "liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:endraw", "liquid-code: ", "liquid-delimiter:%}"]
        },
        { "{% comment %}open", ["liquid-delimiter:{%", "liquid-code: ", "liquid-tagname:comment", "liquid-code: ", "liquid-delimiter:%}", "liquid-comment:open"] },
        { "a {{ x", ["liquid-text:a ", "liquid-delimiter:{{", "liquid-code: x"] },
        { "{%", ["liquid-delimiter:{%"] },
    };

    public static TheoryData<string, string[]> IssueRows => new()
    {
        { "Hello {{ Name }} {% if x %}{% endif %}", [] },
        { "a\nb {{ x", ["Line 2, column 3: " + _openOutputMessage] },
        { "{% if x", ["Line 1, column 1: " + _openTagMessage] },
        { "ab {%", ["Line 1, column 4: " + _openTagMessage] },
        { "x\n{% liquid echo 1 %}", ["Line 2, column 1: " + _liquidTagMessage] },
        { "{%-liquid%}", ["Line 1, column 1: " + _liquidTagMessage] },
        { "{% raw %}{% liquid %}{% endraw %}", ["Line 1, column 10: " + _liquidTagMessage] },
        { "{% liquid", ["Line 1, column 1: " + _liquidTagMessage, "Line 1, column 1: " + _openTagMessage] },
    };

    [Theory]
    [MemberData(nameof(SpanRows))]
    public void Render_PlainTextPart_GivesASegmentForEachKindOfSpanInTheOrderOfTheText(string text, string[] expected)
    {
        // Act
        var cut = RenderEditor(text, lookup: _subject);

        // Assert
        Assert.Equal(expected, SegmentsOf(cut));
    }

    [Theory]
    [MemberData(nameof(IssueRows))]
    public void Render_Text_ShowsTheLineTheColumnAndTheMessageOfEachIssueWithNoCall(string text, string[] expected)
    {
        // Act
        var cut = RenderEditor(text);

        // Assert
        Assert.Equal(expected, cut.FindAll("[data-issue]").Select(static issue => issue.TextContent));
        _queries.DidNotReceiveWithAnyArgs().CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Text_HighlightsTheTagNamesAndKeepsEachCharacterInTheLayer()
    {
        // Arrange
        const string text = "{% if x %}Hi {{ Name | upcase }}{% endif %}";

        // Act
        var cut = RenderEditor(text);

        // Assert
        Assert.Equal(["if", "endif"], cut.FindAll(".liquid-tagname").Select(static span => span.TextContent));
        Assert.Equal("upcase", cut.Find(".liquid-filtername").TextContent);
        Assert.Equal(text + "\n", cut.Find("pre").TextContent);
    }

    [Fact]
    public void Render_EachKindOfSpan_GetsTheClassOfItsKind()
    {
        // Act
        var cut = RenderEditor("t{{ 'q' | plus: 1 }}{% comment %}c{% endcomment %}{% raw %}r{% endraw %}", lookup: _subject);

        // Assert
        Assert.Equal("'q'", cut.Find(".liquid-quoted").TextContent);
        Assert.Equal("1", cut.Find(".liquid-number").TextContent);
        Assert.Equal("c", cut.Find(".liquid-comment").TextContent);
        Assert.Equal("r", cut.Find(".liquid-raw").TextContent);
        Assert.Equal("t", cut.Find(".liquid-text").TextContent);
        Assert.NotEmpty(cut.FindAll(".liquid-code"));
        Assert.NotEmpty(cut.FindAll(".liquid-delimiter"));
    }

    [Fact]
    public void Render_HtmlPart_HighlightsTheHtmlInTheTextSpans()
    {
        // Act
        var cut = RenderEditor("<a href=\"{{ Link }}\">{{ Name }}</a>");

        // Assert
        Assert.Equal(["a", "a"], cut.FindAll(".html-tagname").Select(static span => span.TextContent));
        Assert.Equal("href", cut.Find(".html-attribute").TextContent);
        Assert.Equal(["\"", "\""], cut.FindAll(".html-value").Select(static span => span.TextContent));
        Assert.Equal(4, cut.FindAll(".liquid-delimiter").Count);
    }

    [Fact]
    public void Render_HtmlPartWithALessThanInLiquidCode_StartsNoTagThere()
    {
        // Act
        var cut = RenderEditor("{{ a<b }}<i>x</i>");

        // Assert
        Assert.Equal(["i", "i"], cut.FindAll(".html-tagname").Select(static span => span.TextContent));
    }

    [Fact]
    public void Render_PlainTextPart_HighlightsNoHtml()
    {
        // Act
        var cut = RenderEditor("<p>{{ x }}</p>", lookup: _subject);

        // Assert
        Assert.Empty(cut.FindAll(".html-tagname"));
        Assert.Equal("<p>", cut.Find(".liquid-text").TextContent);
    }

    [Fact]
    public void Render_OpenOutput_MarksItWithNoCall()
    {
        var cut = RenderEditor("a {{ x");

        Assert.Equal("1:3", cut.Find("mark.template-issue").GetAttribute("data-mark"));
        Assert.Equal("Line 1, column 3: " + _openOutputMessage, cut.Find("[data-issue]").TextContent);
        _queries.DidNotReceiveWithAnyArgs().CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_LiquidTag_MarksItWithNoCall()
    {
        // Act
        var cut = RenderEditor("a\n{% liquid echo 1 %}");

        // Assert
        Assert.Equal("2:1", cut.Find("mark.template-issue").GetAttribute("data-mark"));
        _queries.DidNotReceiveWithAnyArgs().CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Input_NewText_GivesTheTextToTextChanged()
    {
        // Arrange
        const string newText = "ab";
        var texts = new List<string>();
        var cut = RenderEditor("a", texts.Add);

        // Act
        cut.Find("textarea").Input(newText);

        // Assert
        Assert.Equal([newText], texts);
    }

    [Fact]
    public void Input_ThreeChangesAndAPause_CallsTheCheckOneTimeWithTheLastText()
    {
        // Arrange
        const string firstText = "ab";
        const string secondText = "abc";
        const string lastText = "abcd";
        var cut = RenderEditor("a");

        // Act
        cut.Find("textarea").Input(firstText);
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        cut.Find("textarea").Input(secondText);
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        cut.Find("textarea").Input(lastText);
        _clock.Advance(TimeSpan.FromMilliseconds(499));
        _queries.DidNotReceiveWithAnyArgs().CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>());

        _clock.Advance(TimeSpan.FromMilliseconds(1));

        // Assert
        cut.WaitForAssertion(() => _queries.Received(1).CheckTemplateAsync(_lookup, lastText, Arg.Any<CancellationToken>()));
        _queries.DidNotReceive().CheckTemplateAsync(_lookup, firstText, Arg.Any<CancellationToken>());
        _queries.DidNotReceive().CheckTemplateAsync(_lookup, secondText, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Input_SecondInputWhileTextChangedOfTheFirstRuns_ChecksOnlyTheLaterTextWithNoError()
    {
        // Arrange
        const string firstText = "ab";
        const string laterText = "abc";
        var firstChange = new TaskCompletionSource();
        var changes = new Queue<Task>([firstChange.Task, Task.CompletedTask]);
        var cut = Render<LiquidTemplateEditor>(p => p.Add(x => x.Lookup, _lookup).Add(x => x.Text, "a").Add(x => x.TextChanged, _ => changes.Dequeue()));
        cut.Find("textarea").Input(firstText);
        cut.Find("textarea").Input(laterText);

        // Act
        await cut.InvokeAsync(firstChange.SetResult);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => _queries.Received(1).CheckTemplateAsync(_lookup, laterText, Arg.Any<CancellationToken>()));
        _ = _queries.DidNotReceive().CheckTemplateAsync(_lookup, firstText, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Input_OneKeyAndItsCheckWithNoNewIssue_RendersTheTextAreaOneTime()
    {
        // Arrange
        const string newText = "ab";
        var host = Render<EditorHost>();
        var area = host.FindComponent<HighlightedTextArea>();
        var before = area.RenderCount;

        // Act
        host.Find("textarea").Input(newText);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        host.WaitForAssertion(() => _queries.Received(1).CheckTemplateAsync(_lookup, newText, Arg.Any<CancellationToken>()));
        await host.InvokeAsync(static () => { });
        host.WaitForAssertion(() => Assert.Equal((newText, 1), (host.Find("textarea").GetAttribute("value"), area.RenderCount - before)));
    }

    [Fact]
    public void Input_CheckGivesAnIssueWithAPosition_MarksTheLineAndTheColumn()
    {
        // Arrange
        const string text = "ab\ncd x";
        const string message = "The tag is not known.";
        GivenCheck([new TemplateIssue(message, 2, 4)]);
        var cut = RenderEditor(text);

        // Act
        cut.Find("textarea").Input(text);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("2:4", cut.Find("mark.template-issue").GetAttribute("data-mark")));
        Assert.Equal("x", cut.Find("mark.template-issue").TextContent);
        Assert.Equal($"Line 2, column 4: {message}", cut.Find("[data-issue]").TextContent);
        _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Input_CheckGivesAnIssueWithNoPosition_ShowsOnlyItsMessage()
    {
        // Arrange
        const string text = "{{ x | shout }}";
        const string message = "The filter shout is not known.";
        GivenCheck([new TemplateIssue(message, null, null)]);
        var cut = RenderEditor(text);

        // Act
        cut.Find("textarea").Input(text);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(message, cut.Find("[data-issue]").TextContent));
        Assert.Empty(cut.FindAll("mark"));
        _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Input_CheckGivesAnIssueAfterTheEndOfTheText_ShowsOnlyItsMessage()
    {
        // Arrange
        const string text = "a";
        const string message = "The tag has no end.";
        GivenCheck([new TemplateIssue(message, 5, 1)]);
        var cut = RenderEditor(text);

        // Act
        cut.Find("textarea").Input(text);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal($"Line 5, column 1: {message}", cut.Find("[data-issue]").TextContent));
        Assert.Empty(cut.FindAll("mark"));
        _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Input_CheckUnavailable_ShowsThatTheCheckDidNotRun()
    {
        // Arrange
        const string newText = "ab";
        _queries.CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForFailure(new Failure(FailureTypes.Unavailable))));
        var cut = RenderEditor("a");

        // Act
        cut.Find("textarea").Input(newText);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => Assert.Contains(AdminErrors.UnavailableText, cut.Find("[data-state=check-failed]").TextContent, StringComparison.Ordinal));
        _queries.Received(1).CheckTemplateAsync(_lookup, newText, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_IssueOfThePage_ShowsItsMessage()
    {
        // Arrange
        const string message = "The template is not valid.";
        IReadOnlyList<TemplateIssue> issues = [new TemplateIssue(message, null, null)];

        // Act
        var cut = Render<LiquidTemplateEditor>(p => p.Add(x => x.Lookup, _lookup).Add(x => x.Text, "a").Add(x => x.Issues, issues));

        // Assert
        Assert.Equal(message, cut.Find("[data-issue]").TextContent);
    }

    [Fact]
    public async Task CanSaveAsync_CheckGivesAnIssue_GivesFalseAndShowsTheIssue()
    {
        // Arrange
        const string text = "{% if x %}";
        const string message = "The tag has no end.";
        GivenCheck([new TemplateIssue(message, 1, 1)]);
        var cut = RenderEditor(text);

        // Act
        var canSave = await cut.InvokeAsync(() => cut.Instance.CanSaveAsync(Xunit.TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.False(canSave);
        _ = _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Equal($"Line 1, column 1: {message}", cut.Find("[data-issue]").TextContent));
    }

    [Fact]
    public async Task CanSaveAsync_CheckGivesNoIssue_GivesTrue()
    {
        // Arrange
        const string text = "Hi {{ Name }}";
        var cut = RenderEditor(text);

        // Act
        var canSave = await cut.InvokeAsync(() => cut.Instance.CanSaveAsync(Xunit.TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.True(canSave);
        _ = _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CanSaveAsync_CheckUnavailable_GivesTrueSoThatTheSaveGivesItsError()
    {
        // Arrange
        _queries.CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForFailure(new Failure(FailureTypes.Unavailable))));
        const string text = "Hi";
        var cut = RenderEditor(text);

        // Act
        var canSave = await cut.InvokeAsync(() => cut.Instance.CanSaveAsync(Xunit.TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.True(canSave);
        _ = _queries.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void EngineName_OfTheEditor_EqualsTheNameOfTheLiquidEngine()
    {
        // Act and assert
        Assert.Equal(LiquidTemplateEditor.EngineName, LiquidTemplates.Engine.Name);
    }

    /// <summary>The kind and the text of each segment of the highlight layer, with the segments of one kind that a mark splits joined.</summary>
    private static string[] SegmentsOf(IRenderedComponent<LiquidTemplateEditor> cut)
    {
        List<(string Kind, string Text)> segments = [];
        foreach (var element in cut.Find("pre").Children)
        {
            var kind = element.ClassList.Single(static name => name.StartsWith("liquid-", StringComparison.Ordinal));
            if (segments.Count > 0 && segments[^1].Kind == kind)
            {
                segments[^1] = (kind, segments[^1].Text + element.TextContent);
            }
            else
            {
                segments.Add((kind, element.TextContent));
            }
        }

        return [.. segments.Select(static segment => $"{segment.Kind}:{segment.Text}")];
    }

    private void GivenCheck(IReadOnlyList<TemplateIssue> issues) =>
        _queries.CheckTemplateAsync(default, default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForValue(issues)));

    [Fact]
    public void Render_Changed_MarksTheTextAreaWithAYellowBorder()
    {
        // Act
        var cut = Render<LiquidTemplateEditor>(p => p.Add(x => x.Lookup, _lookup).Add(x => x.Text, "a").Add(x => x.Changed, true));

        // Assert
        Assert.Contains("border-warning", cut.Find("textarea").ClassList);
    }

    private IRenderedComponent<LiquidTemplateEditor> RenderEditor(string text, Action<string>? textChanged = null, TemplateLookup? lookup = null) =>
        Render<LiquidTemplateEditor>(p => p.Add(x => x.Lookup, lookup ?? _lookup).Add(x => x.Text, text).Add(x => x.TextChanged, textChanged ?? (static _ => { })));

    /// <summary>A parent that keeps the text of the editor, as the edit page of a template does.</summary>
    private sealed class EditorHost : ComponentBase
    {
        private string _text = "a";

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<LiquidTemplateEditor>(0);
            builder.AddComponentParameter(1, nameof(LiquidTemplateEditor.Lookup), _lookup);
            builder.AddComponentParameter(2, nameof(LiquidTemplateEditor.Text), _text);
            builder.AddComponentParameter(3, nameof(LiquidTemplateEditor.TextChanged), EventCallback.Factory.Create<string>(this, text => _text = text));
            builder.CloseComponent();
        }
    }
}
