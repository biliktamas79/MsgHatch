using Bunit;
using MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes.SubscriptionTestData;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

public sealed class SubscriptionEditorUnitTests : SubscriptionPageContext
{
    private const string _draftSettings = """{"number":"456"}""";

    private static readonly Guid _otherId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    public SubscriptionEditorUnitTests()
    {
        Queries.GetSubscriptionAsync(Id, Arg.Any<CancellationToken>()).Returns(Ok(Subscription()));
    }

    [Fact]
    public void Render_ParentRendersAgainWithTheSameId_KeepsTheDraftAndLoadsNoSecondTime()
    {
        // Arrange
        var cut = Render<SubscriptionEditor>(p => p.Add(x => x.Id, Id));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#msghatch-edit-settings")));
        cut.Find("#msghatch-edit-settings").Change(_draftSettings);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-state=pending]")));

        // Act
        cut.Render(p => p.Add(x => x.Id, Id));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            (_draftSettings, "Changes that are not saved: settings."),
            (cut.Find("#msghatch-edit-settings").GetAttribute("value"), cut.Find("[data-state=pending]").TextContent)));
        Queries.Received(1).GetSubscriptionAsync(Id, Arg.Any<CancellationToken>());
        Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ParentRendersAgainDuringANewDraft_KeepsTheDraft()
    {
        // Arrange
        var cut = Render<SubscriptionEditor>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#msghatch-edit-settings")));
        cut.Find("#msghatch-edit-settings").Change(_draftSettings);
        cut.WaitForAssertion(() => Assert.Equal(_draftSettings, cut.Find("#msghatch-edit-settings").GetAttribute("value")));

        // Act
        cut.Render();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(_draftSettings, cut.Find("#msghatch-edit-settings").GetAttribute("value")));
        Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
        Queries.DidNotReceiveWithAnyArgs().GetSubscriptionAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ParentGivesAnotherId_LoadsTheOtherSubscription()
    {
        // Arrange
        var other = Subscription(id: _otherId, revision: 8);
        Queries.GetSubscriptionAsync(_otherId, Arg.Any<CancellationToken>()).Returns(Ok(other));
        var cut = Render<SubscriptionEditor>(p => p.Add(x => x.Id, Id));
        cut.WaitForAssertion(() => Assert.Equal("3", cut.Find("[data-field=revision]").TextContent));

        // Act
        cut.Render(p => p.Add(x => x.Id, _otherId));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal($"{other.Revision}", cut.Find("[data-field=revision]").TextContent));
        Queries.Received(1).GetSubscriptionAsync(Id, Arg.Any<CancellationToken>());
        Queries.Received(1).GetSubscriptionAsync(_otherId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, "http://localhost/")]
    [InlineData(true, "http://localhost/msghatch/subscriptions")]
    public void NavigateTo_ChangedDraftOfANewSubscription_AsksAndFollowsTheAnswer_I21(bool leave, string expectedUri)
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        question.SetResult(leave);
        var cut = Render<SubscriptionEditor>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#msghatch-edit-settings")));
        cut.Find("#msghatch-edit-settings").Change(_draftSettings);
        cut.WaitForAssertion(() => Assert.Equal(_draftSettings, cut.Find("#msghatch-edit-settings").GetAttribute("value")));

        // Act
        Navigation.NavigateTo(SubscriptionAdminRoutes.List.TrimStart('/'));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal((expectedUri, 1), (Navigation.Uri, question.Invocations.Count)));
    }
}
