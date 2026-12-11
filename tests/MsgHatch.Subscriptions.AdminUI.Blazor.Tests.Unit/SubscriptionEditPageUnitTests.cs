using Bunit;
using Microsoft.AspNetCore.Components.Web;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Api.Contracts;
using MsgHatch.Tests.Shared;
using NSubstitute;
using static MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes.SubscriptionTestData;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

public sealed class SubscriptionEditPageUnitTests : SubscriptionPageContext
{
    private const string _faxSettingsText = "{\n  \"number\": \"123\"\n}";

    private readonly Subscription _stored = Subscription();

    public SubscriptionEditPageUnitTests()
    {
        Queries.GetSubscriptionAsync(Id, Arg.Any<CancellationToken>()).Returns(Ok(_stored));
    }

    [Fact]
    public void Render_StoredSubscription_ShowsItsValuesAndTheIndentedSettings()
    {
        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal($"{_stored.Owner.Level}", cut.Find("#msghatch-edit-level").GetAttribute("value"));
        Assert.Equal(_stored.Owner.Company?.Value, cut.Find("#msghatch-edit-company").GetAttribute("value"));
        Assert.Equal(_stored.Type.Name, cut.Find("#msghatch-edit-type").GetAttribute("value"));
        Assert.Equal(_stored.Channel?.Name, cut.Find("#msghatch-edit-channel").GetAttribute("value"));
        Assert.Equal(_faxSettingsText, cut.Find("#msghatch-edit-settings").GetAttribute("value"));
        Assert.Equal($"{_stored.Revision}", cut.Find("[data-field=revision]").TextContent);
        Assert.Equal("This host reads the settings as FaxSettings.", cut.Find("[data-field=settings-type]").TextContent);
    }

    [Fact]
    public void Render_StoredChannelThatTheTypeDoesNotRegister_KeepsItInTheChannels()
    {
        // Arrange
        Queries.GetSubscriptionAsync(Id, Arg.Any<CancellationToken>()).Returns(Ok(Subscription(type: Notices)));

        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal(
            (",Fax,Pager", "Fax"),
            (string.Join(',', cut.FindAll("#msghatch-edit-channel option").Select(static option => option.GetAttribute("value"))),
                cut.Find("#msghatch-edit-channel").GetAttribute("value")));
    }

    [Theory]
    [InlineData(RecipientKind.ScopeUsers, "Each user that the owner covers gets the message")]
    [InlineData(RecipientKind.Company, "One message goes to the address of the company")]
    [InlineData(RecipientKind.NamedUsers, "Each named user gets the message")]
    [InlineData(RecipientKind.Addresses, "One message goes to the address lists of the settings JSON")]
    public void Render_RecipientKind_ShowsTheHelpOfTheKind(RecipientKind recipients, string start)
    {
        // Act
        var cut = RenderEdit();

        cut.Find("#msghatch-edit-recipients").Change(recipients.ToString());

        // Assert
        Assert.StartsWith(start, cut.Find("[data-field=recipients-help]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_StoredSubscription_PutsTheTitleInTheHeaderAndTheActionsUnderTheScrollingBody()
    {
        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal(
            ("Subscription", true, true, false),
            (cut.Find("[data-edit-header] h1").TextContent, cut.Find("[data-edit-body]").QuerySelector("[data-form=subscription]") is not null,
                cut.Find("[data-edit-actions]").QuerySelector("[data-action=save]") is not null, cut.Find("[data-edit-body]").QuerySelector("[data-action=save]") is not null));
    }

    [Fact]
    public void Render_StoredSubscription_PutsBackOnTheLeftAndDeleteAndSaveOnTheRight()
    {
        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal(
            ("back", SubscriptionAdminRoutes.List.TrimStart('/'), "delete save"),
            (cut.Find("[data-actions-start] a").GetAttribute("data-action"), cut.Find("[data-actions-start] a").GetAttribute("href"),
                string.Join(' ', cut.FindAll("[data-actions-end] button").Select(static button => button.GetAttribute("data-action")))));
    }

    [Fact]
    public void Render_NotFound_ShowsTheMessageOfTheError()
    {
        // Arrange
        const string message = "The subscription does not exist.";
        Queries.GetSubscriptionAsync(Id, Arg.Any<CancellationToken>()).Returns(Fail<Subscription>(FailureTypes.NotFound, message));

        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal(message, cut.Find(".alert-danger").TextContent);
        Assert.Empty(cut.FindAll("[data-action=save]"));
    }

    [Fact]
    public void Render_ChannelsUnavailable_ShowsTheTextOfUnavailable()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Fail<IReadOnlyList<ChannelDescriptor>>(FailureTypes.Unavailable));

        // Act
        var cut = RenderEdit();

        // Assert
        Assert.Equal(AdminErrors.UnavailableText, cut.Find(".alert-danger").TextContent);
        Queries.DidNotReceiveWithAnyArgs().GetSubscriptionAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Change_Settings_ShowsThePendingChanges()
    {
        // Arrange
        var cut = RenderEdit();

        // Act
        cut.Find("#msghatch-edit-settings").Change("""{"number":"456"}""");

        // Assert
        Assert.Equal("Changes that are not saved: settings.", cut.Find("[data-actions-middle] [data-state=pending]").TextContent);
    }

    [Fact]
    public void ClickSave_ChangedSettings_SendsTheExpectedRevisionAndTheTypedSettings()
    {
        // Arrange
        const string number = "456";
        var expected = DraftOfTheStoredSubscription() with { Settings = new FaxSettings(number) };
        var saved = Subscription(settings: expected.Settings, revision: _stored.Revision + 1);
        Commands.UpdateAsync(Id, _stored.Revision, expected, Arg.Any<CancellationToken>()).Returns(Ok(saved));
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-settings").Change($$"""{"number":"{{number}}"}""");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Commands.Received(1).UpdateAsync(Id, _stored.Revision, expected, Arg.Any<CancellationToken>());
        Assert.Equal($"{saved.Revision}", cut.Find("[data-field=revision]").TextContent);
        Assert.Single(cut.FindAll("[data-actions-middle] [data-state=saved]"));
        Assert.Empty(cut.FindAll("[data-state=pending]"));
    }

    [Fact]
    public void ClickSave_ChannelWithNoSettingsTypeInTheHost_SendsTheSettingsAsJsonChannelSettings()
    {
        // Arrange
        const string settings = """{"code":7}""";
        Commands.UpdateAsync(Id, _stored.Revision, Arg.Any<SubscriptionDraft>(), Arg.Any<CancellationToken>()).Returns(Ok(Subscription()));
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-channel").Change(Pager.Name);
        cut.Find("#msghatch-edit-settings").Change(settings);

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Commands.Received(1).UpdateAsync(Id, _stored.Revision, Arg.Is<SubscriptionDraft>(draft =>
            draft.Channel == Pager && draft.Settings is JsonChannelSettings && ((JsonChannelSettings)draft.Settings).Json.GetRawText() == settings),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_OptOutWithNoChannelAndNoSettings_SendsNoChannelAndNoSettings()
    {
        // Arrange
        var expected = DraftOfTheStoredSubscription() with { Kind = SubscriptionKind.OptOut, Channel = null, Settings = null };
        Commands.UpdateAsync(Id, _stored.Revision, expected, Arg.Any<CancellationToken>()).Returns(Ok(Subscription()));
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-kind").Change("OptOut");
        cut.Find("#msghatch-edit-channel").Change("");
        cut.Find("#msghatch-edit-settings").Change(" ");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Commands.Received(1).UpdateAsync(Id, _stored.Revision, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_Conflict_LoadsTheStoredVersionAgainAndShowsTheTextOfConflict()
    {
        // Arrange
        const string number = "456";
        Commands.UpdateAsync(Id, _stored.Revision, Arg.Any<SubscriptionDraft>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(
            FailureOr<Subscription>.ForFailure(new Failure(FailureTypes.Conflict, $"The stored revision of subscription {Id} is 5, not the expected {_stored.Revision}. Read the subscription again."))));
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-settings").Change($$"""{"number":"{{number}}"}""");
        Queries.GetSubscriptionAsync(Id, Arg.Any<CancellationToken>()).Returns(Ok(Subscription(settings: new FaxSettings("789"), revision: 5)));

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal("5", cut.Find("[data-field=revision]").TextContent);
        Assert.Equal("{\n  \"number\": \"789\"\n}", cut.Find("#msghatch-edit-settings").GetAttribute("value"));
        Assert.Equal(AdminErrors.ConflictText, cut.Find(".alert-danger").TextContent);
        var expected = DraftOfTheStoredSubscription() with { Settings = new FaxSettings(number) };
        Commands.Received(1).UpdateAsync(Id, _stored.Revision, expected, Arg.Any<CancellationToken>());
        Queries.Received(2).GetSubscriptionAsync(Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_ValidationFailedOfTheServer_ShowsTheMessageInTheActionBar()
    {
        // Arrange
        const string message = "A mandatory subscription must be a default or company subscription with the recipients ScopeUsers. It has the level User and the recipients ScopeUsers.";
        Commands.UpdateAsync(Id, _stored.Revision, Arg.Any<SubscriptionDraft>(), Arg.Any<CancellationToken>())
            .Returns(Fail<Subscription>(FailureTypes.ValidationFailed, message));
        var cut = RenderEdit();

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal(message, cut.Find("[data-actions-middle] .alert-danger").TextContent);
        Commands.Received(1).UpdateAsync(Id, _stored.Revision, DraftOfTheStoredSubscription(), Arg.Any<CancellationToken>());
        Queries.Received(1).GetSubscriptionAsync(Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_SettingsThatAreNotJson_ShowsValidationFailedAndSendsNothing()
    {
        // Arrange
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-settings").Change("{ number");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal("400", cut.Find(".alert-danger").GetAttribute("data-error-code"));
        Commands.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_UserLevelWithNoUserId_ShowsValidationFailedAndSendsNothing()
    {
        // Arrange
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-level").Change("User");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        Assert.Equal("400", cut.Find(".alert-danger").GetAttribute("data-error-code"));
        Commands.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickDelete_StoredSubscription_ShowsItsDetailsAndTheEffectInTheQuestion()
    {
        // Arrange
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-company").Change("43");

        // Act
        cut.Find("[data-action=delete]").Click();

        // Assert
        Assert.Equal(
            "owner: Company 42, type: Requests, kind: Channel, channel: Fax, recipients: Scope users, mandatory: No, revision: 3",
            string.Join(", ", cut.FindAll(".modal [data-delete-details] [data-detail]").Select(static dd => $"{dd.GetAttribute("data-detail")}: {dd.TextContent}")));
        Assert.Equal((1, 1), (cut.FindAll(".modal [data-delete-effect]").Count, cut.FindAll(".modal [data-delete-warning]").Count));
    }

    [Fact]
    public void ClickDelete_NoAnswer_DeletesNothing()
    {
        // Arrange
        var cut = RenderEdit();

        // Act
        cut.Find("[data-action=delete]").Click();

        // Assert
        Assert.Single(cut.FindAll(".modal"));
        Commands.DidNotReceiveWithAnyArgs().DeleteAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickDelete_Cancelled_DeletesNothing()
    {
        // Arrange
        var cut = RenderEdit();
        cut.Find("[data-action=delete]").Click();

        // Act
        cut.Find("[data-action=cancel-delete]").Click();

        // Assert
        Assert.Empty(cut.FindAll(".modal"));
        Commands.DidNotReceiveWithAnyArgs().DeleteAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickDelete_Confirmed_DeletesTheSubscriptionAndOpensTheList()
    {
        // Arrange
        Commands.DeleteAsync(Id, Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        var cut = RenderEdit();
        cut.Find("[data-action=delete]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        Commands.Received(1).DeleteAsync(Id, Arg.Any<CancellationToken>());
        Assert.Equal("http://localhost/msghatch/subscriptions", Navigation.Uri);
    }

    [Fact]
    public void Change_CompanySettingsAndMandatory_MarksOnlyTheseFieldsWithAYellowBorder()
    {
        // Arrange
        var cut = RenderEdit();
        var before = MarkedOf(cut);

        // Act
        cut.Find("#msghatch-edit-company").Change("43");
        cut.Find("#msghatch-edit-settings").Change("""{"number":"456"}""");
        cut.Find("#msghatch-edit-mandatory").Change(true);

        // Assert
        Assert.Equal(("", "msghatch-edit-company msghatch-edit-settings msghatch-edit-mandatory"), (before, MarkedOf(cut)));
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(Queries.GetChannelsAsync(Arg.Any<CancellationToken>()));
        RenderEdit();

        // Act
        await DisposeComponentsAsync();

        // Assert
        Assert.True(load.Token?.IsCancellationRequested);
    }

    [Fact]
    public async Task ClickDelete_ConfirmedAndThePageClosesBeforeADeleteThatSucceedsEnds_OpensNoList_D384()
    {
        // Arrange
        var delete = CallUntilTheClose.Of(Commands.DeleteAsync(Id, Arg.Any<CancellationToken>()), (Failure?)null);
        var cut = RenderEdit();
        cut.Find("[data-action=delete]").Click();
        var deleting = cut.Find("[data-action=confirm-delete]").ClickAsync(new MouseEventArgs());

        // Act
        await DisposeComponentsAsync();
        await CallUntilTheClose.EndOf(deleting);

        // Assert
        Assert.Equal((true, "http://localhost/"), (delete.Token?.IsCancellationRequested, Navigation.Uri));
    }

    [Fact]
    public void Render_Prerender_MakesNoApiCall_I9()
    {
        // Arrange
        Prerender();

        // Act
        RenderEdit();

        // Assert
        Assert.Equal(0, ApiCalls);
    }

    private static string MarkedOf(IRenderedComponent<SubscriptionEditPage> cut) => string.Join(' ', cut.FindAll(".border-warning").Select(static field => field.Id));

    [Theory]
    [InlineData(false, "http://localhost/")]
    [InlineData(true, "http://localhost/msghatch/subscriptions")]
    public void NavigateTo_ChangedDraft_AsksAndFollowsTheAnswer_I21(bool leave, string expectedUri)
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        question.SetResult(leave);
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-settings").Change("""{"number":"456"}""");

        // Act
        Navigation.NavigateTo(SubscriptionAdminRoutes.List.TrimStart('/'));

        // Assert
        Assert.Equal((expectedUri, 1), (Navigation.Uri, question.Invocations.Count));
    }

    [Fact]
    public void ClickDelete_ConfirmedAfterAChange_OpensTheListWithNoQuestion_I21()
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        question.SetResult(false);
        Commands.DeleteAsync(Id, Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        var cut = RenderEdit();
        cut.Find("#msghatch-edit-settings").Change("""{"number":"456"}""");
        cut.Find("[data-action=delete]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        Assert.Equal(("http://localhost/msghatch/subscriptions", 0), (Navigation.Uri, question.Invocations.Count));
    }

    private IRenderedComponent<SubscriptionEditPage> RenderEdit() => Render<SubscriptionEditPage>(p => p.Add(x => x.Id, Id));

    private SubscriptionDraft DraftOfTheStoredSubscription() =>
        new()
        {
            Owner = _stored.Owner,
            Type = _stored.Type,
            Kind = _stored.Kind,
            Channel = _stored.Channel,
            Settings = _stored.Settings,
            Recipients = _stored.Recipients,
            Mandatory = _stored.Mandatory,
        };
}
