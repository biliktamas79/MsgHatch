using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The button Check of the channel list and the alert of its result (D283).</summary>
public sealed class ChannelListPageCheckUnitTests : RegistryPageContext
{
    [Fact]
    public void Render_Channels_ShowsCheckBetweenHistoryAndViewInEachRow()
    {
        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Equal(
            ["pause history check view edit", "pause history check view edit", "pause history check view edit"],
            cut.FindAll("tr[data-row]").Select(static row => string.Join(' ', row.QuerySelectorAll("[data-action]").Select(static action => action.GetAttribute("data-action")))));
    }

    [Theory]
    [InlineData(null, null, true, "Sms: healthy. The channel is up again.", "alert-success")]
    [InlineData(null, null, false, "Sms: healthy. The state did not change.", "alert-success")]
    [InlineData(503, "Unavailable", true, "Sms: Unavailable. The channel is down now.", "alert-warning")]
    [InlineData(503, "Unavailable", false, "Sms: Unavailable. The state did not change.", "alert-warning")]
    public void ClickCheck_SecondChannel_ChecksThatChannelAndShowsTheTextAndTheClassOfTheResult(
        int? errorCode, string? errorName, bool changed, string expectedText, string expectedClass)
    {
        // Arrange
        Commands.CheckChannelAsync(Sms, Arg.Any<CancellationToken>()).Returns(Ok(new ChannelCheck(Sms, errorCode, errorName, changed)));
        var cut = Render<ChannelListPage>();

        // Act
        cut.FindAll("[data-action=check]")[1].Click();

        // Assert
        var alert = cut.Find("[data-check-result]");
        Assert.Equal((expectedText, true), (alert.TextContent, alert.ClassList.Contains(expectedClass)));
        Commands.Received(1).CheckChannelAsync(Sms, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCheck_ErrorOfTheCommand_ShowsTheTextOfTheErrorWithAlertDanger()
    {
        // Arrange
        Commands.CheckChannelAsync(Email, Arg.Any<CancellationToken>()).Returns(
            ValueTask.FromResult(FailureOr<ChannelCheck>.ForFailure(new Failure(FailureTypes.Rejected, "The token has no role RegistryAdmin."))));
        var cut = Render<ChannelListPage>();

        // Act
        cut.FindAll("[data-action=check]")[0].Click();

        // Assert
        var alert = cut.Find("[data-check-result]");
        Assert.Equal((AdminErrors.RejectedText, true), (alert.TextContent, alert.ClassList.Contains("alert-danger")));
        Commands.Received(1).CheckChannelAsync(Email, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCheck_Result_ReadsTheChannelsAgain()
    {
        // Arrange
        Commands.CheckChannelAsync(Email, Arg.Any<CancellationToken>()).Returns(Ok(new ChannelCheck(Email, 503, "Unavailable", Changed: true)));
        var cut = Render<ChannelListPage>();

        // Act
        cut.FindAll("[data-action=check]")[0].Click();

        // Assert
        Commands.Received(1).CheckChannelAsync(Email, Arg.Any<CancellationToken>());
        Queries.Received(2).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCheck_RunningCheck_DisablesTheCheckButtonsUntilTheResult()
    {
        // Arrange
        var result = new TaskCompletionSource<FailureOr<ChannelCheck>>();
        Commands.CheckChannelAsync(Fax, Arg.Any<CancellationToken>()).Returns(new ValueTask<FailureOr<ChannelCheck>>(result.Task));
        var cut = Render<ChannelListPage>();

        // Act
        cut.FindAll("[data-action=check]")[2].Click();
        var whileRunning = DisabledFlagsOf(cut);
        result.SetResult(FailureOr<ChannelCheck>.ForValue(new ChannelCheck(Fax, ErrorCode: null, ErrorName: null, Changed: false)));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(("True True True", "False False False"), (whileRunning, DisabledFlagsOf(cut))));
        Commands.Received(1).CheckChannelAsync(Fax, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_NoCheck_ShowsNoResult()
    {
        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Empty(cut.FindAll("[data-check-result]"));
        Commands.DidNotReceiveWithAnyArgs().CheckChannelAsync(default, Xunit.TestContext.Current.CancellationToken);
    }

    private static string DisabledFlagsOf(IRenderedComponent<ChannelListPage> cut) =>
        string.Join(' ', cut.FindAll("[data-action=check]").Select(static button => button.HasAttribute("disabled")));
}
