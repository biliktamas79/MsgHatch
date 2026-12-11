using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The edit page of the stored settings of one channel (D284, D287), on the channels of <see cref="RegistryPageContext"/>.</summary>
public sealed class ChannelEditPageUnitTests : RegistryPageContext
{
    private static readonly ChannelEntry _stored = new(Email, "Shop email", null, Enabled: false, Revision: 2, new DateTime(2029, 12, 31, 0, 0, 0, DateTimeKind.Utc));

    /// <summary>The channel Email with a stored name and a stored enabled flag, and the description of the code.</summary>
    private static readonly RegistryChannel _storedEmail = Channels[0] with { Name = "Shop email", Enabled = false, Entry = _stored };

    [Fact]
    public void Render_ChannelWithNoEntry_ShowsEmptyTextFieldsWithTheValuesOfTheCodeAsPlaceholders()
    {
        // Act
        var cut = RenderPage("Email");

        // Assert
        Assert.Equal(
            ("", "Email channel", "", "Sends emails", true),
            (ValueOf(cut, "display-name"), PlaceholderOf(cut, "display-name"), ValueOf(cut, "description"), PlaceholderOf(cut, "description"),
                cut.Find("[data-field=enabled]").HasAttribute("checked")));
    }

    [Fact]
    public void Render_ChannelWithAStoredEntry_ShowsTheStoredValuesAndThePlaceholderOfAnEmptyFieldOnlyForAStoredText()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]));

        // Act
        var cut = RenderPage("Email");

        // Assert
        Assert.Equal(
            ("Shop email", "An empty field gives the value of the code.", "", "Sends emails", false, "2"),
            (ValueOf(cut, "display-name"), PlaceholderOf(cut, "display-name"), ValueOf(cut, "description"), PlaceholderOf(cut, "description"),
                cut.Find("[data-field=enabled]").HasAttribute("checked"), cut.Find("[data-field=revision]").TextContent));
    }

    [Fact]
    public void Render_KnownChannel_ShowsTheHelpTextUnderTheEnabledFlag()
    {
        // Act
        var cut = RenderPage("Email");

        // Assert
        var help = cut.Find("[data-field=enabled-help]");
        Assert.Equal(
            ("A change applies to the next events. The outbox still sends the messages that it holds. Another process applies the change within its refresh interval.", 1),
            (help.TextContent, help.PreviousElementSibling!.QuerySelectorAll("[data-field=enabled]").Length));
    }

    [Fact]
    public void ClickSave_EmptyTextFields_SavesNullForTheTextsWithTheRevisionOfTheRead()
    {
        // Arrange
        Commands.SaveChannelAsync(Arg.Any<ChannelEntry>(), Arg.Any<CancellationToken>()).Returns(static call => Ok(call.Arg<ChannelEntry>() with { Revision = 3 }));
        var cut = RenderPage("Email");
        cut.Find("[data-field=display-name]").Change(" ");
        cut.Find("[data-field=enabled]").Change(false);

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Commands.Received(1).SaveChannelAsync(new ChannelEntry(Email, null, null, Enabled: false, Revision: 2, default), Arg.Any<CancellationToken>());
        Queries.Received(2).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_TypedText_SavesItAndShowsSavedWithTheValuesOfASecondRead()
    {
        // Arrange
        const string typedName = "Shop email";
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok(Channels), Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]));
        Commands.SaveChannelAsync(Arg.Any<ChannelEntry>(), Arg.Any<CancellationToken>()).Returns(Ok(_stored));
        var cut = RenderPage("Email");
        cut.Find("[data-field=display-name]").Change(typedName);

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal(
            ("Saved.", _stored.DisplayName, "2", 1, 0),
            (cut.Find("[data-actions-middle] [data-state=saved]").TextContent, ValueOf(cut, "display-name"), cut.Find("[data-field=revision]").TextContent,
                cut.FindAll("[data-action=reset]").Count, cut.FindAll("[data-state=pending]").Count));
        Commands.Received(1).SaveChannelAsync(new ChannelEntry(Email, typedName, null, Enabled: true, Revision: 2, default), Arg.Any<CancellationToken>());
        Queries.Received(2).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_Conflict_ReadsTheChannelAgainAndShowsTheTextOfConflict()
    {
        // Arrange
        const string typedName = "My name";
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok(Channels), Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]));
        Commands.SaveChannelAsync(Arg.Any<ChannelEntry>(), Arg.Any<CancellationToken>()).Returns(Fail<ChannelEntry>(FailureTypes.Conflict));
        var cut = RenderPage("Email");
        cut.Find("[data-field=display-name]").Change(typedName);

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal(
            (AdminErrors.ConflictText, _stored.DisplayName, 0),
            (cut.Find("[data-actions-middle] .alert-danger").TextContent, ValueOf(cut, "display-name"), cut.FindAll("[data-state=saved]").Count));
        Commands.Received(1).SaveChannelAsync(new ChannelEntry(Email, typedName, null, Enabled: true, Revision: 2, default), Arg.Any<CancellationToken>());
        Queries.Received(2).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_Error_ShowsTheTextOfTheErrorAndKeepsTheFields()
    {
        // Arrange
        const string errorText = "DisplayName has at most 200 characters.";
        const string typedName = "My name";
        Commands.SaveChannelAsync(Arg.Any<ChannelEntry>(), Arg.Any<CancellationToken>()).Returns(
            ValueTask.FromResult(FailureOr<ChannelEntry>.ForFailure(new Failure(FailureTypes.ValidationFailed, errorText))));
        var cut = RenderPage("Email");
        cut.Find("[data-field=display-name]").Change(typedName);

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal(
            (errorText, typedName),
            (cut.Find("[data-actions-middle] .alert-danger").TextContent, ValueOf(cut, "display-name")));
        Commands.Received(1).SaveChannelAsync(new ChannelEntry(Email, typedName, null, Enabled: true, Revision: 2, default), Arg.Any<CancellationToken>());
        Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_PendingChanges_ShowsTheNamesOfTheChangedFields()
    {
        // Arrange
        var cut = RenderPage("Email");

        // Act
        cut.Find("[data-field=description]").Change("New description");
        cut.Find("[data-field=enabled]").Change(false);

        // Assert
        Assert.Equal("Changes that are not saved: Description, Enabled.", cut.Find("[data-actions-middle] [data-state=pending]").TextContent);
    }

    [Fact]
    public void Render_Actions_HaveBackOnTheLeftAndResetOnlyForAStoredEntryBeforeSaveOnTheRight()
    {
        // Act
        var withNoEntry = RenderPage("Email");
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]));
        var withAnEntry = RenderPage("Email");

        // Assert
        Assert.Equal(
            (RegistryAdminRoutes.Channels.TrimStart('/'), "save", "reset save"),
            (withAnEntry.Find("[data-actions-start] [data-action=back]").GetAttribute("href"), ActionsOf(withNoEntry), ActionsOf(withAnEntry)));
    }

    [Fact]
    public void ClickReset_StoredEntry_AsksWithTheStoredValuesAndThatTheChannelIsEnabledAfterTheReset()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]));
        var cut = RenderPage("Email");

        // Act
        cut.Find("[data-action=reset]").Click();

        // Assert
        Assert.Equal(
            ("Reset", "Do you want to reset the channel Email?", "Shop email|Value of the code|No|2", "The reset cannot be undone."),
            (cut.Find("[data-dialog] .modal-title").TextContent, cut.Find("[data-dialog] .modal-body > p").TextContent,
                string.Join('|', cut.FindAll("[data-detail]").Select(static detail => detail.TextContent)), cut.Find("[data-delete-warning]").TextContent));
        Assert.Contains("The channel is disabled now, and it is enabled after the reset.", cut.Find("[data-reset-effect]").TextContent, StringComparison.Ordinal);
        Commands.DidNotReceive().ResetChannelAsync(Arg.Any<ChannelId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmReset_StoredEntry_ResetsAndShowsTheValuesOfTheCodeOfASecondRead()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>([_storedEmail]), Ok(Channels));
        Commands.ResetChannelAsync(Arg.Any<ChannelId>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        var cut = RenderPage("Email");
        cut.Find("[data-action=reset]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        Assert.Equal(
            ("", "Email channel", true, "save", 0),
            (ValueOf(cut, "display-name"), PlaceholderOf(cut, "display-name"), cut.Find("[data-field=enabled]").HasAttribute("checked"), ActionsOf(cut),
                cut.FindAll("[data-dialog]").Count));
        Commands.Received(1).ResetChannelAsync(Email, Arg.Any<CancellationToken>());
        Queries.Received(2).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_UnknownChannel_ShowsNotFoundAndNoSave()
    {
        // Act
        var cut = RenderPage("Pager");

        // Assert
        Assert.Equal(("404", ""), (cut.Find(".alert-danger").GetAttribute("data-error-code"), ActionsOf(cut)));
    }

    [Fact]
    public void Change_Fields_MarksOnlyTheChangedFieldsWithAYellowBorder()
    {
        // Arrange
        var cut = RenderPage("Email");
        var before = MarkedOf(cut);

        // Act
        cut.Find("[data-field=description]").Change("New description");
        cut.Find("[data-field=enabled]").Change(false);

        // Assert
        Assert.Equal(("", "description enabled"), (before, MarkedOf(cut)));
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(Queries.GetChannelsAsync(Arg.Any<CancellationToken>()));
        Render<ChannelEditPage>(parameters => parameters.Add(page => page.ChannelName, "Email"));

        // Act
        await DisposeComponentsAsync();

        // Assert
        Assert.True(load.Token?.IsCancellationRequested);
    }

    [Fact]
    public void Render_Prerender_MakesNoApiCall_I9()
    {
        // Arrange
        Prerender();

        // Act
        Render<ChannelEditPage>(parameters => parameters.Add(page => page.ChannelName, "Email"));

        // Assert
        Assert.Equal(0, ApiCalls);
    }

    [Theory]
    [InlineData(false, "http://localhost/")]
    [InlineData(true, "http://localhost/msghatch/channels")]
    public void NavigateTo_ChangedDraft_AsksAndFollowsTheAnswer_I21(bool leave, string expectedUri)
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        question.SetResult(leave);
        var cut = RenderPage(Email.Name);
        cut.Find("[data-field=display-name]").Change("Mail");

        // Act
        Navigation.NavigateTo(RegistryAdminRoutes.Channels.TrimStart('/'));

        // Assert
        Assert.Equal((expectedUri, 1), (Navigation.Uri, question.Invocations.Count));
    }

    [Fact]
    public void NavigateTo_NoChange_LeavesWithNoQuestion_I21()
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        question.SetResult(false);
        RenderPage(Email.Name);

        // Act
        Navigation.NavigateTo(RegistryAdminRoutes.Channels.TrimStart('/'));

        // Assert
        Assert.Equal(("http://localhost/msghatch/channels", 0), (Navigation.Uri, question.Invocations.Count));
    }

    private static string MarkedOf(IRenderedComponent<ChannelEditPage> cut) =>
        string.Join(' ', cut.FindAll(".border-warning").Select(static field => field.GetAttribute("data-field")));

    private IRenderedComponent<ChannelEditPage> RenderPage(string channel) =>
        Render<ChannelEditPage>(parameters => parameters.Add(page => page.ChannelName, channel));

    private static string? ValueOf(IRenderedComponent<ChannelEditPage> cut, string field) => cut.Find($"[data-field={field}]").GetAttribute("value");

    private static string? PlaceholderOf(IRenderedComponent<ChannelEditPage> cut, string field) => cut.Find($"[data-field={field}]").GetAttribute("placeholder");

    private static string ActionsOf(IRenderedComponent<ChannelEditPage> cut) =>
        string.Join(' ', cut.FindAll("[data-actions-end] [data-action]").Select(static action => action.GetAttribute("data-action")));
}
