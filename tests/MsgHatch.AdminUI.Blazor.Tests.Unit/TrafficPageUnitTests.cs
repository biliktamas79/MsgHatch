using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed class TrafficPageUnitTests : RegistryPageContext
{
    private static readonly MessageType _requests = new("Requests");
    private static readonly DateTime _from = new(2030, 1, 1, 10, 0, 5, DateTimeKind.Utc);

    public TrafficPageUnitTests()
    {
        DeliveryQueries.GetTrafficAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new TrafficReport(
            [new MessageCount { Type = _requests, Channel = null, Status = DeliveryStatus.Failed, Test = true, Count = 4, OldestDueAtUtc = null }],
            [
                new MessageCount
                {
                    Type = _requests,
                    Channel = Email,
                    Status = DeliveryStatus.Pending,
                    Test = true,
                    Count = 7,
                    OldestDueAtUtc = new DateTime(2029, 12, 31, 23, 55, 0, DateTimeKind.Utc),
                },
                new MessageCount { Type = _requests, Channel = Sms, Status = DeliveryStatus.Done, Test = false, Count = 12, OldestDueAtUtc = null },
            ])));
    }

    [Fact]
    public void Render_NoFilter_ReadsTheTrafficWithNoFilter()
    {
        // Act
        Render<TrafficPage>();

        // Assert
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Report_ShowsTheRowsOfTheInboxAndOfTheOutbox()
    {
        // Act
        var cut = Render<TrafficPage>();

        // Assert
        Assert.Equal(["Requests Failed Yes 4"], cut.FindAll("tr[data-inbox-row]").Select(SpacedTextOf));
        Assert.Equal(
            ["Requests Email Pending Yes 7 2029-12-31 23:55:00 UTC", "Requests Sms Done No 12"],
            cut.FindAll("tr[data-outbox-row]").Select(SpacedTextOf));
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_RowWithAStatusThatTheEnumDoesNotDefine_ShowsTheCountWithNoLink()
    {
        // Arrange
        var unknownStatus = (DeliveryStatus)(-1);
        var row = new MessageCount { Type = _requests, Channel = Email, Status = unknownStatus, Test = false, Count = 3, OldestDueAtUtc = null };
        DeliveryQueries.GetTrafficAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new TrafficReport([row], [row])));

        // Act
        var cut = Render<TrafficPage>();

        // Assert
        Assert.Equal(["Requests Unknown No 3"], cut.FindAll("tr[data-inbox-row]").Select(SpacedTextOf));
        Assert.Equal(["Requests Email Unknown No 3"], cut.FindAll("tr[data-outbox-row]").Select(SpacedTextOf));
        Assert.Empty(cut.FindAll("a[data-count]"));
    }

    [Fact]
    public void Render_TimeFilters_LinksEachCountToItsListWithTheFiltersOfItsRow()
    {
        // Arrange
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("#msghatch-traffic-from").Change("2030-01-01T10:00:05");

        // Assert
        Assert.Equal(
            [
                DeliveryAdminRoutes.InboxOf(DeliveryStatus.Failed, _requests, _from, includeTest: true).TrimStart('/'),
                DeliveryAdminRoutes.OutboxOf(DeliveryStatus.Pending, _requests, Email, createdFromUtc: _from, includeTest: true).TrimStart('/'),
                DeliveryAdminRoutes.OutboxOf(DeliveryStatus.Done, _requests, Sms, createdFromUtc: _from).TrimStart('/'),
            ],
            cut.FindAll("a[data-count]").Select(static link => link.GetAttribute("href")));
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery { CreatedFromUtc = _from }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ChangeStatus_Failed_ReadsTheTrafficWithTheStatusAtOnce()
    {
        // Arrange
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("#msghatch-traffic-status").Change("Failed");

        // Assert
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery { Status = DeliveryStatus.Failed }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ChangeFilters_StatusTimesAndTest_ReadsTheTrafficWithEachFilter()
    {
        // Arrange
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("#msghatch-traffic-status").Change("Failed");
        cut.Find("#msghatch-traffic-from").Change("2030-01-01T10:00:05");
        cut.Find("#msghatch-traffic-to").Change("2030-01-02T10:00:05");
        cut.Find("#msghatch-traffic-test").Change(true);

        // Assert
        var query = DeliveryQueries.ReceivedCalls().Select(static call => (TrafficQuery)call.GetArguments()[0]!).Last();
        Assert.Equal(
            (new TrafficQuery { CreatedFromUtc = _from, CreatedToUtc = _from.AddDays(1), Status = DeliveryStatus.Failed, IncludeTest = true }, DateTimeKind.Utc),
            (query, query.CreatedFromUtc!.Value.Kind));
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery { Status = DeliveryStatus.Failed }, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery { CreatedFromUtc = _from, Status = DeliveryStatus.Failed }, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery
        {
            CreatedFromUtc = _from,
            CreatedToUtc = _from.AddDays(1),
            Status = DeliveryStatus.Failed,
        }, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery
        {
            CreatedFromUtc = _from,
            CreatedToUtc = _from.AddDays(1),
            Status = DeliveryStatus.Failed,
            IncludeTest = true,
        }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Unavailable_ShowsTheTextOfUnavailableAndNoList()
    {
        // Arrange
        DeliveryQueries.GetTrafficAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Fail<TrafficReport>(FailureTypes.Unavailable));

        // Act
        var cut = Render<TrafficPage>();

        // Assert
        Assert.Equal((AdminErrors.UnavailableText, 0), (cut.Find(".alert-danger").TextContent, cut.FindAll("[data-section]").Count));
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ReportNotReadYet_ShowsTheLoadingStateOfEachStore()
    {
        // Arrange
        DeliveryQueries.GetTrafficAsync(default!, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(new ValueTask<FailureOr<TrafficReport>>(new TaskCompletionSource<FailureOr<TrafficReport>>().Task));

        // Act
        var cut = Render<TrafficPage>();

        // Assert
        Assert.Equal(2, cut.FindAll("[data-state=loading]").Count);
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_EmptyReport_ShowsTheEmptyTextOfEachStore()
    {
        // Arrange
        DeliveryQueries.GetTrafficAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new TrafficReport([], [])));

        // Act
        var cut = Render<TrafficPage>();

        // Assert
        Assert.Equal(["There are no received messages.", "There are no outgoing messages."], cut.FindAll("[data-state=empty]").Select(static text => text.TextContent));
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickDeleteTestData_TestDataOfAllTenants_AsksTheQuestionAndDeletesNothing()
    {
        // Arrange
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("[data-action=delete-test-data]").Click();

        // Assert
        Assert.Contains("Delete each test message of all tenants", cut.Find("[data-dialog]").TextContent, StringComparison.Ordinal);
        DeliveryCommands.DidNotReceiveWithAnyArgs().DeleteTestDataAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmDeleteTestData_TestDataOfAllTenants_DeletesShowsTheCountsAndReadsTheTrafficAgain()
    {
        // Arrange
        DeliveryCommands.DeleteTestDataAsync(Arg.Any<CancellationToken>()).Returns(Ok(new DeletedMessages(3, 5)));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=delete-test-data]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        DeliveryCommands.Received(1).DeleteTestDataAsync(Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
        Assert.Equal(
            ("Deleted 3 received messages and 5 outgoing messages.", 0),
            (cut.Find("[data-deleted-result].alert-success").TextContent, cut.FindAll("[data-dialog]").Count));
    }

    [Fact]
    public void CancelDeleteTestData_TestDataOfAllTenants_ClosesTheQuestionAndDeletesNothing()
    {
        // Arrange
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=delete-test-data]").Click();

        // Act
        cut.Find("[data-action=cancel-delete]").Click();

        // Assert
        Assert.Empty(cut.FindAll("[data-dialog]"));
        DeliveryCommands.DidNotReceiveWithAnyArgs().DeleteTestDataAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmDeleteTestData_Rejected_ShowsTheTextOfRejected()
    {
        // Arrange
        DeliveryCommands.DeleteTestDataAsync(Arg.Any<CancellationToken>()).Returns(Fail<DeletedMessages>(FailureTypes.Rejected));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=delete-test-data]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        Assert.Equal(AdminErrors.RejectedText, cut.Find("[data-deleted-result].alert-danger").TextContent);
        DeliveryCommands.Received(1).DeleteTestDataAsync(Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickPurge_ButtonOfTheTrafficPage_OpensTheDialogWithTheCurrentTimeAndAMaximumOf1000()
    {
        // Arrange
        Time.Advance(TimeSpan.FromMilliseconds(1500));
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("[data-action=purge]").Click();

        // Assert
        Assert.Equal(
            ("Purge", "2030-01-01T00:00:01", "1000"),
            (cut.Find("[data-dialog] .modal-title").TextContent, cut.Find("#msghatch-purge-before").GetAttribute("value"),
                cut.Find("#msghatch-purge-max").GetAttribute("value")));
    }

    [Fact]
    public void ClickPurge_ButtonOfTheTrafficPage_GivesTheMaximumInputTheRangeOfTheRule_D484()
    {
        // Arrange
        var cut = Render<TrafficPage>();

        // Act
        cut.Find("[data-action=purge]").Click();

        // Assert
        Assert.Equal(("1", "10000"), (cut.Find("#msghatch-purge-max").GetAttribute("min"), cut.Find("#msghatch-purge-max").GetAttribute("max")));
    }

    [Fact]
    public void ConfirmPurge_TimeAndMaximum_PurgesShowsTheCountsAndReadsTheTrafficAgain()
    {
        // Arrange
        DeliveryCommands.PurgeAsync(default, default, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeletedMessages(10, 20)));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("#msghatch-purge-before").Change("2029-12-01T00:00:00");
        cut.Find("#msghatch-purge-max").Change("50");
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        DeliveryCommands.Received(1).PurgeAsync(
            Arg.Is<DateTime>(time => time == new DateTime(2029, 12, 1, 0, 0, 0, DateTimeKind.Utc) && time.Kind == DateTimeKind.Utc), 50, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
        Assert.Equal(
            ("Deleted 10 received messages and 20 outgoing messages.", 0),
            (cut.Find("[data-deleted-result]").TextContent, cut.FindAll("[data-dialog]").Count));
    }

    [Fact]
    public void ConfirmPurge_DefaultValues_PurgesBeforeTheCurrentTimeToTheSecondWithAMaximumOf1000()
    {
        // Arrange
        Time.Advance(TimeSpan.FromMilliseconds(1500));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        DeliveryCommands.Received(1).PurgeAsync(new DateTime(2030, 1, 1, 0, 0, 1, DateTimeKind.Utc), 1000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmPurge_SecondClickWhileThePurgeRuns_MakesNoSecondCall_I13()
    {
        // Arrange
        DeliveryCommands.PurgeAsync(default, default, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(new ValueTask<FailureOr<DeletedMessages>>(new TaskCompletionSource<FailureOr<DeletedMessages>>().Task));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();
        cut.Find("[data-action=confirm-purge]").Click();

        // Act
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        Assert.True(cut.Find("[data-action=confirm-purge]").HasAttribute("disabled"));
        DeliveryCommands.ReceivedWithAnyArgs(1).PurgeAsync(default, default, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10001")]
    public void ConfirmPurge_MaximumOutsideTheRange_ShowsValidationFailedInTheDialogAndPurgesNothing(string maximum)
    {
        // Arrange
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("#msghatch-purge-max").Change(maximum); // D484: the range is 1 to 10,000
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        Assert.Equal((maximum, "400"), (maximum, cut.Find("[data-dialog] .alert-danger").GetAttribute("data-error-code")));
        DeliveryCommands.DidNotReceiveWithAnyArgs().PurgeAsync(default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmPurge_NoTime_ShowsValidationFailedInTheDialogAndPurgesNothing()
    {
        // Arrange
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("#msghatch-purge-before").Change(string.Empty);
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        Assert.Equal("400", cut.Find("[data-dialog] .alert-danger").GetAttribute("data-error-code"));
        DeliveryCommands.DidNotReceiveWithAnyArgs().PurgeAsync(default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmPurge_Rejected_ShowsTheTextOfRejectedInTheDialog()
    {
        // Arrange
        DeliveryCommands.PurgeAsync(default, default, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Fail<DeletedMessages>(FailureTypes.Rejected));
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("[data-action=confirm-purge]").Click();

        // Assert
        Assert.Equal(AdminErrors.RejectedText, cut.Find("[data-dialog] .alert-danger").TextContent);
        DeliveryCommands.Received(1).PurgeAsync(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), 1000, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(1).GetTrafficAsync(new TrafficQuery(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickBack_PurgeDialog_ClosesTheDialogAndPurgesNothing()
    {
        // Arrange
        var cut = Render<TrafficPage>();
        cut.Find("[data-action=purge]").Click();

        // Act
        cut.Find("[data-dialog] [data-action=back]").Click();

        // Assert
        Assert.Empty(cut.FindAll("[data-dialog]"));
        DeliveryCommands.DidNotReceiveWithAnyArgs().PurgeAsync(default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(DeliveryQueries.GetTrafficAsync(Arg.Any<TrafficQuery>(), Arg.Any<CancellationToken>()));
        Render<TrafficPage>();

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
        Render<TrafficPage>();

        // Assert
        Assert.Equal(0, ApiCalls);
    }
}
