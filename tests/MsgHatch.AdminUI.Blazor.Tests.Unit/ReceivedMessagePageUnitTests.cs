using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed class ReceivedMessagePageUnitTests : RegistryPageContext
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly DateTime _created = new(2030, 1, 1, 10, 0, 5, DateTimeKind.Utc);

    /// <summary>The action, and the clicks that start it: a retry with one click, and a cancel with the yes to its question (D261).</summary>
    public static TheoryData<string, string[]> StartRows => new()
    {
        { "retry", ["[data-action=retry]"] },
        { "cancel", ["[data-action=cancel]", ".modal [data-action=confirm]"] },
    };

    [Fact]
    public void Render_Message_ReadsAPageOfItsOneIdWithTheTestMessages()
    {
        // Arrange
        GivenMessage(Summary());

        // Act
        RenderPage();

        // Assert
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Message_ShowsTheSummary()
    {
        // Arrange
        GivenMessage(Summary());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(
            [
                ("id", "00000000-0000-0000-0000-000000000001"), ("status", "Pending"), ("type", "Requests"), ("tenant", "Tenant1"),
                ("tries", "1 / 5"), ("created", "2030-01-01 10:00:05 UTC"), ("last-try", "2030-01-01 10:01:05 UTC"),
                ("next-try", "2030-01-01 10:02:05 UTC"), ("lease", "2030-01-01 10:03:05 UTC"), ("expires", ""),
                ("last-error", "Timeout of the handler"), ("content-version", "3"), ("outgoing", "Show the outgoing messages of this event"),
            ],
            cut.FindAll("dd[data-field]").Select(field => (field.GetAttribute("data-field")!, SpacedTextOf(field))));
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Message_LinksToTheOutboxListOfItsSourceMessage()
    {
        // Arrange
        GivenMessage(Summary());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal("msghatch/outbox?source=00000000-0000-0000-0000-000000000001", cut.Find("[data-action=outgoing]").GetAttribute("href"));
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_TestMessage_LinksToTheOutboxListWithTheTestMessages()
    {
        // Arrange
        GivenMessage(Summary(MessageFlags.Test));

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal("msghatch/outbox?source=00000000-0000-0000-0000-000000000001&test=true", cut.Find("[data-action=outgoing]").GetAttribute("href"));
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickShowContent_Event_ReadsTheEventOnlyAfterTheClick()
    {
        // Arrange
        GivenMessage(Summary());
        DeliveryQueries.GetReceivedContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, "{\"id\":1}")));
        var cut = RenderPage();
        var beforeTheClick = DeliveryQueries.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IDeliveryQueries.GetReceivedContentAsync));

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        Assert.Equal((0, "{\n  \"id\": 1\n}"), (beforeTheClick, cut.Find("[data-content]").TextContent));
        DeliveryQueries.Received(1).GetReceivedContentAsync(_id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickShowContent_Rejected_ShowsTheTextOfRejectedAndKeepsTheSummary()
    {
        // Arrange
        GivenMessage(Summary());
        DeliveryQueries.GetReceivedContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Fail<MessageContent>(FailureTypes.Rejected));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        Assert.Equal((AdminErrors.RejectedText, "Requests"), (cut.Find(".alert-danger").TextContent, cut.Find("[data-field=type]").TextContent));
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickRetry_ChangedOne_RetriesTheQueryOfTheIdShowsTheCountsAndReadsTheMessageAgain()
    {
        // Arrange
        GivenMessage(Summary());
        DeliveryCommands.RetryReceivedAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 1)));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=retry]").Click();

        // Assert
        Assert.Equal("Matched 1, changed 1.", cut.Find("[data-action-result].alert-success").TextContent);
        DeliveryCommands.Received(1).RetryReceivedAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().CancelReceivedAsync(default!, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(StartRows))]
    public void Click_SecondClickWhileTheActionRuns_MakesNoSecondCall_I13(string action, string[] start)
    {
        // Arrange
        GivenMessage(Summary());
        var running = new ValueTask<FailureOr<DeliveryActionResult>>(new TaskCompletionSource<FailureOr<DeliveryActionResult>>().Task);
        DeliveryCommands.RetryReceivedAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(running);
        DeliveryCommands.CancelReceivedAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(running);
        var cut = RenderPage();
        ClickEach(cut, start);

        // Act
        cut.Find($"[data-action={action}]").Click();

        // Assert
        Assert.Equal([true, true], cut.FindAll("[data-action=retry], [data-action=cancel]").Select(static button => button.HasAttribute("disabled")));
        Assert.Single(DeliveryCommands.ReceivedCalls());
    }

    [Fact]
    public void ClickCancelTheMessage_OpensTheQuestionAndCancelsNothing()
    {
        // Arrange
        GivenMessage(Summary());
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=cancel]")));

        // Act
        cut.Find("[data-action=cancel]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("Cancel the message", "Cancel the message", "Cancel this received message? A cancel changes only a pending message with no active lease. It cannot be undone.",
                "Back", true),
            (cut.Find("[data-action=cancel]").TextContent, cut.Find(".modal .modal-title").TextContent, cut.Find(".modal [data-question]").TextContent,
                cut.Find(".modal [data-actions-start] [data-action=back]").TextContent, cut.Find(".modal [data-actions-end] [data-action=confirm]").ClassList.Contains("btn-danger"))));
        Assert.Empty(DeliveryCommands.ReceivedCalls());
    }

    [Fact]
    public void ClickBack_QuestionOfTheCancel_CancelsNothing()
    {
        // Arrange
        GivenMessage(Summary());
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=cancel]")));
        cut.Find("[data-action=cancel]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".modal")));

        // Act
        cut.Find(".modal [data-action=back]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal")));
        Assert.Empty(DeliveryCommands.ReceivedCalls());
    }

    [Fact]
    public void ConfirmCancel_Question_CancelsTheMessage()
    {
        // Arrange
        GivenMessage(Summary());
        DeliveryCommands.CancelReceivedAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 1)));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=cancel]")));
        cut.Find("[data-action=cancel]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".modal")));

        // Act
        cut.Find(".modal [data-action=confirm]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(("Matched 1, changed 1.", 0), (cut.Find("[data-action-result].alert-success").TextContent, cut.FindAll(".modal").Count)));
        DeliveryCommands.Received(1).CancelReceivedAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().RetryReceivedAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCancel_ChangedZero_ShowsThatTheMessageDidNotChange()
    {
        // Arrange
        GivenMessage(Summary());
        DeliveryCommands.CancelReceivedAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 0)));
        var cut = RenderPage();
        cut.Find("[data-action=cancel]").Click();

        // Act
        cut.Find(".modal [data-action=confirm]").Click();

        // Assert
        Assert.Equal("The message did not change, because it is done, cancelled, leased, or expired.", cut.Find("[data-action-result]").TextContent);
        DeliveryCommands.Received(1).CancelReceivedAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().RetryReceivedAsync(default!, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_EmptyPage_ShowsNotFoundAndTheLinkBackWithNoAction()
    {
        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(
            (FailureTypes.NotFound.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), "msghatch/inbox", 0),
            (cut.Find(".alert-danger").GetAttribute("data-error-code"), cut.Find("[data-action=back]").GetAttribute("href"), cut.FindAll("[data-action=retry]").Count));
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Unavailable_ShowsTheTextOfUnavailable()
    {
        // Arrange
        DeliveryQueries.GetReceivedMessagesAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Fail<MessagePage<ReceivedMessageSummary>>(FailureTypes.Unavailable));

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(AdminErrors.UnavailableText, cut.Find(".alert-danger").TextContent);
        DeliveryQueries.Received(1).GetReceivedMessagesAsync(Arg.Is<InboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(DeliveryQueries.GetReceivedMessagesAsync(Arg.Any<InboxQuery>(), Arg.Any<CancellationToken>()));
        RenderPage();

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
        RenderPage();

        // Assert
        Assert.Equal(0, ApiCalls);
    }

    private static bool IsOneMessage(InboxQuery query) =>
        query.Ids is [var id] && id == _id && query with { Ids = null } == new InboxQuery { IncludeTest = true, Limit = 1 };

    private static ReceivedMessageSummary Summary(MessageFlags flags = MessageFlags.None) =>
        new()
        {
            Delivery = new DeliveryState
            {
                Id = _id,
                Status = DeliveryStatus.Pending,
                TryCount = 1,
                MaxTryCount = 5,
                CreatedAtUtc = _created,
                LastTryAtUtc = _created.AddMinutes(1),
                NextTryAtUtc = _created.AddMinutes(2),
                LeaseUntilUtc = _created.AddMinutes(3),
                ExpiresAtUtc = null,
                LastError = "Timeout of the handler",
            },
            Tenant = new TenantId("Tenant1"),
            Type = new MessageType("Requests"),
            ContentVersion = 3,
            Flags = flags,
        };

    private static void ClickEach(IRenderedComponent<ReceivedMessagePage> cut, string[] selectors)
    {
        foreach (var selector in selectors)
        {
            cut.Find(selector).Click();
        }
    }

    private void GivenMessage(ReceivedMessageSummary summary) =>
        DeliveryQueries.GetReceivedMessagesAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new MessagePage<ReceivedMessageSummary>([summary], null)));

    private IRenderedComponent<ReceivedMessagePage> RenderPage() => Render<ReceivedMessagePage>(p => p.Add(x => x.Id, _id));
}
