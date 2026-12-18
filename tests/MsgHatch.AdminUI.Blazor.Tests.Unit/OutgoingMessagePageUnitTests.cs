using Bunit;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed partial class OutgoingMessagePageUnitTests : RegistryPageContext
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid _otherId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid _source = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
    private static readonly DateTime _created = new(2030, 1, 1, 10, 0, 5, DateTimeKind.Utc);

    /// <summary>The action, and the clicks that start it: a retry with one click, and a cancel with the yes to its question (D261).</summary>
    public static TheoryData<string, string[]> StartRows => new()
    {
        { "retry", ["[data-action=retry]"] },
        { "cancel", ["[data-action=cancel]", ".modal [data-action=confirm]"] },
    };

    [Fact]
    public void Render_Message_ShowsTheSummary()
    {
        // Arrange
        GivenMessage(Detail());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(
            [
                ("id", "00000000-0000-0000-0000-000000000001"), ("status", "Failed"), ("type", "Requests"), ("channel", "Email"),
                ("target", "User 1"), ("tenant", "Tenant1"), ("tries", "2 / 8"), ("created", "2030-01-01 10:00:05 UTC"),
                ("last-try", "2030-01-01 10:01:05 UTC"), ("next-try", "2030-01-01 10:02:05 UTC"), ("lease", ""), ("expires", "2030-01-02 10:00:05 UTC"),
                ("last-error", "Timeout: The provider did not answer."), ("content-type", "application/json, version 2"),
                ("source", "00000000-0000-0000-0000-0000000000aa"),
            ],
            cut.FindAll("dd[data-field]").Select(field => (field.GetAttribute("data-field")!, SpacedTextOf(field))));
    }

    [Fact]
    public void Render_Message_LinksTheSourceToThePageOfTheReceivedMessage()
    {
        // Arrange
        GivenMessage(Detail());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal("msghatch/inbox/00000000-0000-0000-0000-0000000000aa", cut.Find("[data-action=source]").GetAttribute("href"));
    }

    [Fact]
    public void Render_TwoTries_ShowsARowForEachTryInTheOrderOfTheNumbers()
    {
        // Arrange
        GivenMessage(Detail());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(
            [
                "1 2030-01-01 10:00:10 UTC 2030-01-01 10:00:11 UTC TransientError Timeout: The provider did not answer.",
                "2 2030-01-01 10:01:04 UTC 2030-01-01 10:01:05 UTC Succeeded provider-7",
            ],
            cut.FindAll("tr[data-try]").Select(SpacedTextOf));
    }

    [Fact]
    public void Render_TryWithAProviderResponse_ShowsTheResponseUnderTheProviderMessageId_D409()
    {
        // Arrange
        var detail = Detail();
        GivenMessage(detail with { Tries = [detail.Tries[1] with { ProviderResponse = "2.0.0 Ok: queued as provider-7" }] });

        // Act
        var cut = RenderPage();

        // Assert
        var response = cut.Find("tr[data-try] [data-provider-response]");
        Assert.Equal(("2.0.0 Ok: queued as provider-7", "provider-7"), (response.TextContent, response.PreviousSibling?.TextContent.Trim()));
    }

    [Fact]
    public void Render_NoTries_ShowsTheTextOfNoTries()
    {
        // Arrange
        GivenMessage(Detail() with { Tries = [] });

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal((1, 0), (cut.FindAll("[data-state=no-tries]").Count, cut.FindAll("tr[data-try]").Count));
    }

    [Fact]
    public void Render_Trace_ShowsTheTraceAsIndentedJson()
    {
        // Arrange
        GivenMessage(Detail());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal("{\n  \"rule\": \"Requests\",\n  \"names\": [\n    \"Zoé\"\n  ]\n}", cut.Find("[data-trace]").TextContent);
    }

    [Fact]
    public void Render_NoTrace_ShowsTheTextOfNoTrace()
    {
        // Arrange
        GivenMessage(Detail() with { Trace = null });

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal((1, 0), (cut.FindAll("[data-state=no-trace]").Count, cut.FindAll("[data-trace]").Count));
    }

    [Fact]
    public void Render_Message_ReadsNoContent()
    {
        // Arrange
        GivenMessage(Detail());

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal((1, 0), (cut.FindAll("[data-action=show-content]").Count, cut.FindAll("[data-content]").Count));
        DeliveryQueries.DidNotReceiveWithAnyArgs().GetOutgoingContentAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickShowContent_Json_ShowsTheContentAsIndentedJson()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, "{\"to\":\"a@example.com\"}")));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        Assert.Equal(("{\n  \"to\": \"a@example.com\"\n}", 0), (cut.Find("[data-content]").TextContent, cut.FindAll("[data-action=show-content]").Count));
    }

    [Fact]
    public void ClickShowContent_TextThatIsNotJson_ShowsTheText()
    {
        // Arrange
        const string content = "not { json";
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, content)));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        Assert.Equal(content, cut.Find("[data-content]").TextContent);
    }

    [Fact]
    public void ClickShowContent_Rejected_ShowsTheTextOfRejectedOnlyInTheContentArea()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Fail<MessageContent>(FailureTypes.Rejected));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        Assert.Equal(
            (AdminErrors.RejectedText, 2, "Failed"),
            (cut.Find(".alert-danger").TextContent, cut.FindAll("tr[data-try]").Count, cut.Find("[data-field=status] [data-status]").TextContent));
    }

    [Fact]
    public void SetId_OtherMessageAfterShowContent_HidesTheContentOfTheFirstMessage()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingMessageAsync(_otherId, Arg.Any<CancellationToken>()).Returns(Ok(Detail(_otherId)));
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, "{}")));
        var cut = RenderPage();
        cut.Find("[data-action=show-content]").Click();

        // Act
        cut.Render(p => p.Add(x => x.Id, _otherId));

        // Assert
        Assert.Equal((0, 1), (cut.FindAll("[data-content]").Count, cut.FindAll("[data-action=show-content]").Count));
        DeliveryQueries.Received(1).GetOutgoingMessageAsync(_otherId, Arg.Any<CancellationToken>());
        DeliveryQueries.DidNotReceive().GetOutgoingContentAsync(_otherId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickRetry_ChangedOne_RetriesTheQueryOfTheIdShowsTheCountsAndReadsTheMessageAgain()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryCommands.RetryOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 1)));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=retry]").Click();

        // Assert
        Assert.Equal("Matched 1, changed 1.", cut.Find("[data-action-result].alert-success").TextContent);
        DeliveryCommands.Received(1).RetryOutgoingAsync(Arg.Is<OutboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().CancelOutgoingAsync(default!, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(StartRows))]
    public void Click_SecondClickWhileTheActionRuns_MakesNoSecondCall_I13(string action, string[] start)
    {
        // Arrange
        GivenMessage(Detail());
        var running = new ValueTask<FailureOr<DeliveryActionResult>>(new TaskCompletionSource<FailureOr<DeliveryActionResult>>().Task);
        DeliveryCommands.RetryOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(running);
        DeliveryCommands.CancelOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(running);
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
        GivenMessage(Detail());
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=cancel]")));

        // Act
        cut.Find("[data-action=cancel]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("Cancel the message", "Cancel the message", "Cancel this outgoing message? A cancel changes only a pending message with no active lease. It cannot be undone.",
                "Back", true),
            (cut.Find("[data-action=cancel]").TextContent, cut.Find(".modal .modal-title").TextContent, cut.Find(".modal [data-question]").TextContent,
                cut.Find(".modal [data-actions-start] [data-action=back]").TextContent, cut.Find(".modal [data-actions-end] [data-action=confirm]").ClassList.Contains("btn-danger"))));
        Assert.Empty(DeliveryCommands.ReceivedCalls());
    }

    [Fact]
    public void ClickBack_QuestionOfTheCancel_CancelsNothing()
    {
        // Arrange
        GivenMessage(Detail());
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
        GivenMessage(Detail());
        DeliveryCommands.CancelOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 1)));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=cancel]")));
        cut.Find("[data-action=cancel]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".modal")));

        // Act
        cut.Find(".modal [data-action=confirm]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(("Matched 1, changed 1.", 0), (cut.Find("[data-action-result].alert-success").TextContent, cut.FindAll(".modal").Count)));
        DeliveryCommands.Received(1).CancelOutgoingAsync(Arg.Is<OutboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().RetryOutgoingAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCancel_ChangedZero_ShowsThatTheMessageDidNotChange()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryCommands.CancelOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new DeliveryActionResult(1, 0)));
        var cut = RenderPage();
        cut.Find("[data-action=cancel]").Click();

        // Act
        cut.Find(".modal [data-action=confirm]").Click();

        // Assert
        Assert.Equal(
            "The message did not change, because it is done, cancelled, leased, or expired.",
            cut.Find("[data-action-result]").TextContent);
        DeliveryCommands.Received(1).CancelOutgoingAsync(Arg.Is<OutboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryCommands.DidNotReceiveWithAnyArgs().RetryOutgoingAsync(default!, Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickCancel_Rejected_ShowsTheTextOfRejected()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryCommands.CancelOutgoingAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Fail<DeliveryActionResult>(FailureTypes.Rejected));
        var cut = RenderPage();
        cut.Find("[data-action=cancel]").Click();

        // Act
        cut.Find(".modal [data-action=confirm]").Click();

        // Assert
        Assert.Equal(AdminErrors.RejectedText, cut.Find("[data-action-result].alert-danger").TextContent);
        DeliveryCommands.Received(1).CancelOutgoingAsync(Arg.Is<OutboxQuery>(query => IsOneMessage(query)), Arg.Any<CancellationToken>());
        DeliveryQueries.Received(2).GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_NotFound_ShowsTheErrorAndTheLinkBackWithNoAction()
    {
        // Arrange
        DeliveryQueries.GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>()).Returns(Fail<OutgoingMessageDetail>(FailureTypes.NotFound));

        // Act
        var cut = RenderPage();

        // Assert
        Assert.Equal(
            (FailureTypes.NotFound.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), "msghatch/outbox", 0, 0),
            (cut.Find(".alert-danger").GetAttribute("data-error-code"), cut.Find("[data-action=back]").GetAttribute("href"),
                cut.FindAll("[data-action=retry]").Count, cut.FindAll("[data-action=cancel]").Count));
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(DeliveryQueries.GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>()));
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

    private static OutgoingMessageDetail Detail(Guid? id = null) =>
        new(
            new OutgoingMessageSummary
            {
                Delivery = new DeliveryState
                {
                    Id = id ?? _id,
                    Status = DeliveryStatus.Failed,
                    TryCount = 2,
                    MaxTryCount = 8,
                    CreatedAtUtc = _created,
                    LastTryAtUtc = _created.AddMinutes(1),
                    NextTryAtUtc = _created.AddMinutes(2),
                    LeaseUntilUtc = null,
                    ExpiresAtUtc = _created.AddDays(1),
                    LastError = "Timeout: The provider did not answer.",
                },
                SourceMessageId = _source,
                Tenant = new TenantId("Tenant1"),
                Type = new MessageType("Requests"),
                Channel = Email,
                Target = new DeliveryTarget(DeliveryTargetKind.User, "1"),
                ContentType = "application/json",
                ContentVersion = 2,
                Flags = MessageFlags.None,
            },
            "{\"rule\":\"Requests\",\"names\":[\"Zoé\"]}",
            [
                new PublishTry
                {
                    OutgoingMessageId = id ?? _id,
                    TryNumber = 1,
                    StartedAtUtc = _created.AddSeconds(5),
                    FinishedAtUtc = _created.AddSeconds(6),
                    Outcome = PublishOutcome.TransientError,
                    ProviderMessageId = null,
                    ErrorCode = 503,
                    ErrorName = "Timeout",
                    ErrorMessage = "The provider did not answer.",
                },
                new PublishTry
                {
                    OutgoingMessageId = id ?? _id,
                    TryNumber = 2,
                    StartedAtUtc = _created.AddSeconds(59),
                    FinishedAtUtc = _created.AddMinutes(1),
                    Outcome = PublishOutcome.Succeeded,
                    ProviderMessageId = "provider-7",
                    ErrorCode = null,
                    ErrorName = null,
                    ErrorMessage = null,
                },
            ]);

    private static bool IsOneMessage(OutboxQuery query) => query.Ids is [var id] && id == _id && query with { Ids = null } == new OutboxQuery
    {
        IncludeTest = true,
    };

    private static void ClickEach(IRenderedComponent<OutgoingMessagePage> cut, string[] selectors)
    {
        foreach (var selector in selectors)
        {
            cut.Find(selector).Click();
        }
    }

    private void GivenMessage(OutgoingMessageDetail detail) =>
        DeliveryQueries.GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(detail));

    private IRenderedComponent<OutgoingMessagePage> RenderPage() => Render<OutgoingMessagePage>(p => p.Add(x => x.Id, _id));
}
