using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed class ChannelListPageUnitTests : RegistryPageContext
{
    [Fact]
    public void Render_Channels_ShowsEachRowWithItsFeaturesItsEnabledFlagItsMessageTypeCountAndTheAddressesOfViewAndEdit()
    {
        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        var rows = cut.FindAll("tr[data-row]");
        Assert.Equal(
            ["Email", "Email channel", "LanguagesRichText", "Yes", "3", "Up", "No down state recorded", "1 day: 100 %1 week: 100 %30 days: 100 %", "", "", "", "PauseHistory Check View Edit"], rows[0].Children.Select(SpacedTextOf));
        Assert.Equal(["Sms", "Text messages", "", "No", "1", "Up", "No down state recorded", "1 day: 100 %1 week: 100 %30 days: 100 %", "", "", "", "PauseHistory Check View Edit"], rows[1].Children.Select(SpacedTextOf));
        Assert.Equal(["Fax", "Fax", "GroupDelivery", "Yes", "0", "Up", "No down state recorded", "1 day: 100 %1 week: 100 %30 days: 100 %", "", "", "", "PauseHistory Check View Edit"], rows[2].Children.Select(SpacedTextOf));
        Assert.Equal(
            ("Channels", 2, RegistryAdminRoutes.Channel(Email).TrimStart('/'), RegistryAdminRoutes.ChannelEdit(Email).TrimStart('/')),
            (cut.Find("[data-list-header] h1").TextContent, rows[0].QuerySelectorAll("[data-feature].badge").Length,
                rows[0].QuerySelector("[data-action=view]")?.GetAttribute("href"), rows[0].QuerySelector("[data-action=edit]")?.GetAttribute("href")));
        Queries.Received(1).GetChannelHistoryAsync(Email, Arg.Any<CancellationToken>());
        Queries.Received(1).GetChannelHistoryAsync(Sms, Arg.Any<CancellationToken>());
        Queries.Received(1).GetChannelHistoryAsync(Fax, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ChannelStates_ShowsTheBadgeTheReasonAndTheSinceTextOfEachChannel()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>(
        [
            Channels[0] with { Current = new()
            {
                Channel = Email,
                Version = 1,
                Kind = ChannelStateKind.Down,
                SinceUtc = Now.AddHours(-76),
                PreviousKind = null,
                PreviousDuration = null,
                Reason = ChannelDownReason.Errors,
                NextCheckAtUtc = Now,
                ErrorCode = 503,
                ErrorName = "Unavailable",
                Note = null,
            } },
            Channels[1] with
            {
                Current = new()
                {
                    Channel = Sms,
                    Version = 4,
                    Kind = ChannelStateKind.Down,
                    SinceUtc = Now.AddMinutes(-125),
                    PreviousKind = ChannelStateKind.Up,
                    PreviousDuration = TimeSpan.FromHours(2),
                    Reason = ChannelDownReason.Operator,
                    NextCheckAtUtc = null,
                    ErrorCode = null,
                    ErrorName = null,
                    Note = "maintenance",
                },
            },
            Channels[2] with { Current = new()
            {
                Channel = Fax,
                Version = 2,
                Kind = ChannelStateKind.Up,
                SinceUtc = Now.AddMinutes(-12),
                PreviousKind = ChannelStateKind.Down,
                PreviousDuration = TimeSpan.FromMinutes(4),
                Reason = null,
                NextCheckAtUtc = null,
                ErrorCode = null,
                ErrorName = null,
                Note = null,
            } },
        ]));

        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Equal(
            [
                ("Down Unavailable", "text-bg-danger", "2029-12-28 20:00 UTC (3 d 4 h)"),
                ("Down Paused maintenance", "text-bg-danger", "2029-12-31 21:55 UTC (2 h 5 min), after Up for 2 h 0 min"),
                ("Up", "text-bg-success", "2029-12-31 23:48 UTC (12 min), after Down for 4 min"),
            ],
            cut.FindAll("tr[data-row]").Select(row => (
                SpacedTextOf(row.QuerySelector("[data-cell=state]")!), row.QuerySelector("[data-cell=state] .badge")!.ClassList[1],
                SpacedTextOf(row.QuerySelector("[data-cell=since]")!))));
    }

    [Fact]
    public void ClickHistory_SecondChannel_OpensTheDialogWithTheHistoryOfThatChannel()
    {
        // Arrange
        var cut = Render<ChannelListPage>();
        Assert.Empty(cut.FindAll("[data-dialog]"));
        Queries.ClearReceivedCalls();

        // Act
        cut.FindAll("[data-action=history]")[1].Click();

        // Assert
        Assert.Equal("History of Sms", cut.Find("[data-dialog] .modal-title").TextContent);
        Queries.Received(1).GetChannelHistoryAsync(Sms, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickClose_OpenHistory_ClosesTheDialog()
    {
        // Arrange
        var cut = Render<ChannelListPage>();
        cut.FindAll("[data-action=history]")[0].Click();

        // Act
        cut.Find("[data-dialog] [data-action=close]").Click();

        // Assert
        Assert.Empty(cut.FindAll("[data-dialog]"));
    }

    [Fact]
    public void Render_NoChannel_ShowsTheEmptyText()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryChannel>>([]));

        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Equal("There are no channels.", cut.Find("[data-state=empty]").TextContent);
        Queries.DidNotReceiveWithAnyArgs().GetChannelHistoryAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ChannelsUnavailable_ShowsTheTextOfUnavailable()
    {
        // Arrange
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Fail<IReadOnlyList<RegistryChannel>>(FailureTypes.Unavailable));

        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Equal(AdminErrors.UnavailableText, cut.Find(".alert-danger").TextContent);
        Queries.DidNotReceive().GetMessageTypesAsync(Arg.Any<CancellationToken>());
        Queries.DidNotReceiveWithAnyArgs().GetChannelHistoryAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_MessageTypesRejected_ShowsTheTextOfRejected()
    {
        // Arrange
        Queries.GetMessageTypesAsync(Arg.Any<CancellationToken>()).Returns(Fail<IReadOnlyList<RegistryMessageType>>(FailureTypes.Rejected));

        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        Assert.Equal((AdminErrors.RejectedText, 0), (cut.Find(".alert-danger").TextContent, cut.FindAll("tr[data-row]").Count));
        Queries.DidNotReceiveWithAnyArgs().GetChannelHistoryAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(DeliveryQueries.GetChannelsAsync(Arg.Any<CancellationToken>()));
        Render<ChannelListPage>();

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
        Render<ChannelListPage>();

        // Assert
        Assert.Equal(0, ApiCalls);
    }
}
