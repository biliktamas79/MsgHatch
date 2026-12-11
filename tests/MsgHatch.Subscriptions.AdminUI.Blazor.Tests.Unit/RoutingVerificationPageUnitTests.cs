using Bunit;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;
using NSubstitute;
using static MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes.SubscriptionTestData;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

public sealed class RoutingVerificationPageUnitTests : SubscriptionPageContext
{
    [Fact]
    public void ClickRun_UsersLanguagesAndMessageType_SendsTheRequestAndShowsTheReport()
    {
        // Arrange
        const string errorName = "NotFound";
        var passed = new RoutingCheck(Requests, "R1", SubscriptionOwner.Default, new DeliveryTarget(DeliveryTargetKind.User, "1"), Fax, "en",
            RoutingCheckOutcome.Passed, null, null, null);
        var failed = passed with { TestCase = "R2", Outcome = RoutingCheckOutcome.Failed, ErrorCode = 404, ErrorName = errorName };
        Verifier.VerifyAsync(Arg.Any<RoutingVerificationRequest>(), Arg.Any<CancellationToken>()).Returns(Ok(new RoutingVerificationReport([passed, failed])));
        var cut = Render<RoutingVerificationPage>();
        cut.Find("#msghatch-verify-users").Change("1\n2");
        cut.Find("#msghatch-verify-languages").Change("en\nhu");
        cut.Find("#msghatch-verify-type").Change(Requests.Name);

        // Act
        cut.Find("[data-action=verify]").Click();

        // Assert
        Assert.Equal("Passed: 1. Failed: 1. Skipped: 0.", cut.Find("[data-field=totals]").TextContent);
        var rows = cut.FindAll("tr[data-row]");
        Assert.Equal(["Passed", Requests.Name, "R1", "Default", "User 1", Fax.Name, "en", ""], rows[0].Children.Select(static cell => cell.TextContent));
        Assert.Equal(errorName, rows[1].Children[7].TextContent);
        Verifier.Received(1).VerifyAsync(ARequestOf([new UserId("1"), new UserId("2")], ["en", "hu"], Requests), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickRun_EmptyReport_ShowsThatTheVerificationFoundNothingToCheck()
    {
        // Arrange
        Verifier.VerifyAsync(Arg.Any<RoutingVerificationRequest>(), Arg.Any<CancellationToken>()).Returns(Ok(new RoutingVerificationReport([])));
        var cut = Render<RoutingVerificationPage>();

        // Act
        cut.Find("[data-action=verify]").Click();

        // Assert
        Assert.Equal("The verification found nothing to check.", cut.Find("[data-state=empty]").TextContent);
        Verifier.Received(1).VerifyAsync(ARequestOf([], ["en"], type: null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickRun_Unavailable_ShowsTheTextOfUnavailable()
    {
        // Arrange
        Verifier.VerifyAsync(Arg.Any<RoutingVerificationRequest>(), Arg.Any<CancellationToken>()).Returns(Fail<RoutingVerificationReport>(FailureTypes.Unavailable));
        var cut = Render<RoutingVerificationPage>();

        // Act
        cut.Find("[data-action=verify]").Click();

        // Assert
        Assert.Equal(AdminErrors.UnavailableText, cut.Find(".alert-danger").TextContent);
        Assert.Empty(cut.FindAll("[data-field=totals]"));
        Verifier.Received(1).VerifyAsync(ARequestOf([], ["en"], type: null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickRun_UserIdThatIsNotValid_ShowsValidationFailedAndSendsNothing()
    {
        // Arrange
        var cut = Render<RoutingVerificationPage>();
        cut.Find("#msghatch-verify-users").Change(new string('u', 257));

        // Act
        cut.Find("[data-action=verify]").Click();

        // Assert
        Assert.Equal("400", cut.Find(".alert-danger").GetAttribute("data-error-code"));
        Verifier.DidNotReceiveWithAnyArgs().VerifyAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(Queries.GetMessageTypesAsync(Arg.Any<MessageTypeQuery>(), Arg.Any<CancellationToken>()));
        Render<RoutingVerificationPage>();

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
        Render<RoutingVerificationPage>();

        // Assert
        Assert.Equal(0, ApiCalls);
    }

    [Fact]
    public void Render_Page_PutsBackOnTheLeftAndRunOnTheRightOfTheActions_I18()
    {
        // Act
        var cut = Render<RoutingVerificationPage>();

        // Assert
        Assert.Equal(
            ("Routing verification", true, "back", SubscriptionAdminRoutes.List.TrimStart('/'), "verify"),
            (cut.Find("[data-edit-header] h1").TextContent, cut.Find("[data-edit-body]").QuerySelector("[data-form=verification]") is not null,
                cut.Find("[data-actions-start] a").GetAttribute("data-action"), cut.Find("[data-actions-start] a").GetAttribute("href"),
                cut.Find("[data-actions-end] button").GetAttribute("data-action")));
    }

    private static RoutingVerificationRequest ARequestOf(UserId[] users, string[] languages, MessageType? type) =>
        Arg.Is<RoutingVerificationRequest>(request => request.TestUsers.SequenceEqual(users) && request.Languages.SequenceEqual(languages) && request.Type == type);
}
