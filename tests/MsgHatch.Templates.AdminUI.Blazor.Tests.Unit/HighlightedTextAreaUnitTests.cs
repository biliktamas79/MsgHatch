using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace MsgHatch.Templates.AdminUI.Blazor.Tests.Unit;

public sealed class HighlightedTextAreaUnitTests : BunitContext
{
    private const string _module = "./_content/MsgHatch.Templates.AdminUI.Blazor/highlightedTextArea.js";

    [Fact]
    public void Render_SegmentsWithAndWithNoMark_PutsEachSegmentIntoTheLayerWithItsClass()
    {
        // Arrange
        JSInterop.Mode = JSRuntimeMode.Loose;
        const string text = "xy";
        const string issueMark = "1:2";
        IReadOnlyList<TextSegment> segments = [new TextSegment(0, 1, "a"), new TextSegment(1, 1, "b", issueMark)];

        // Act
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, text).Add(x => x.Segments, segments));

        // Assert
        Assert.Equal("x", cut.Find("pre span.a").TextContent);
        var mark = cut.Find("pre mark.template-issue.b");
        Assert.Equal("y", mark.TextContent);
        Assert.Equal(issueMark, mark.GetAttribute("data-mark"));
        Assert.Equal(text, cut.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public void Render_FirstTime_ImportsTheModuleAndKeepsTheScrollOfTheLayersInStep()
    {
        // Arrange
        var module = JSInterop.SetupModule(_module);
        module.SetupVoid("syncScroll", static _ => true).SetVoidResult();

        // Act
        Render<HighlightedTextArea>(p => p.Add(x => x.Text, "x").Add(x => x.Segments, [new TextSegment(0, 1, "a")]));

        // Assert
        module.VerifyInvoke("syncScroll");
    }

    [Fact]
    public void Render_NewText_KeepsTheScrollOfTheLayersInStepAfterTheRender_I6()
    {
        // Arrange
        var module = JSInterop.SetupModule(_module);
        module.SetupVoid("syncScroll", static _ => true).SetVoidResult();
        module.SetupVoid("sync", static _ => true).SetVoidResult();
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, "a").Add(x => x.Segments, [new TextSegment(0, 1, "a")]));

        // Act
        cut.Render(p => p.Add(x => x.Text, "ab").Add(x => x.Segments, [new TextSegment(0, 2, "a")]));

        // Assert
        cut.WaitForAssertion(() => module.VerifyInvoke("sync"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Render_ReadOnly_SetsTheReadOnlyAttributeOfTheTextAreaOnlyWhenTrue(bool readOnly)
    {
        // Arrange
        JSInterop.Mode = JSRuntimeMode.Loose;

        // Act
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, "x").Add(x => x.Segments, [new TextSegment(0, 1, "a")]).Add(x => x.ReadOnly, readOnly));

        // Assert
        Assert.Equal((readOnly, false), (cut.Find("textarea").HasAttribute("readonly"), cut.Find("textarea").HasAttribute("disabled")));
    }

    [Theory]
    [InlineData(false, false, "")]
    [InlineData(true, false, "border-warning")]
    [InlineData(true, true, "is-invalid")]
    public void Render_Changed_MarksTheTextAreaWithAYellowBorderUnlessItIsInvalid(bool changed, bool invalid, string expected)
    {
        // Arrange
        JSInterop.Mode = JSRuntimeMode.Loose;

        // Act
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, "x").Add(x => x.Segments, [new TextSegment(0, 1, "a")]).Add(x => x.Changed, changed)
            .Add(x => x.Invalid, invalid));

        // Assert
        Assert.Equal(expected, string.Join(' ', cut.Find("textarea").ClassList.Where(static name => name is "border-warning" or "is-invalid")));
    }

    [Fact]
    public void Input_NewText_GivesTheTextToTextChanged()
    {
        // Arrange
        JSInterop.Mode = JSRuntimeMode.Loose;
        const string newText = "ab";
        var texts = new List<string>();
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, "a").Add(x => x.Segments, [new TextSegment(0, 1, "a")])
            .Add(x => x.TextChanged, texts.Add));

        // Act
        cut.Find("textarea").Input(newText);

        // Assert
        Assert.Equal([newText], texts);
    }

    [Fact]
    public void Input_ImportOfTheModuleFailed_GivesTheTextToTextChanged_I14()
    {
        // Arrange
        var js = Substitute.For<IJSRuntime>();
        js.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]?>())
            .Returns(ValueTask.FromException<IJSObjectReference>(new JSException("The module was not found.")));
        Services.AddSingleton(js);
        const string newText = "ab";
        var texts = new List<string>();
        var cut = Render<HighlightedTextArea>(p => p.Add(x => x.Text, "a").Add(x => x.Segments, [new TextSegment(0, 1, "a")])
            .Add(x => x.TextChanged, texts.Add));

        // Act
        cut.Find("textarea").Input(newText);

        // Assert
        Assert.Equal([newText], texts);
    }
}
