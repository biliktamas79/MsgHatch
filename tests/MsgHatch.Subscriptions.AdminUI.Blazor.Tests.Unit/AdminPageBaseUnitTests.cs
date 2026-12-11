using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

/// <summary>
/// The policy check of each routable page of the package before its first read (D486): a caller that the policy refuses
/// gets an empty page, and the page calls no query, no command, and no verification.
/// </summary>
public sealed class AdminPageBaseUnitTests : SubscriptionPageContext
{
    public static TheoryData<Type> PageRows { get; } =
    [
        typeof(SubscriptionListPage),
        typeof(SubscriptionEditPage),
        typeof(RoutingVerificationPage),
    ];

    [Theory]
    [MemberData(nameof(PageRows))]
    public void Render_CallerThatThePolicyRefuses_RendersNothingAndCallsNoApi(Type page)
    {
        // Arrange
        Caller.SetPolicies(); // signed in, but the policy refuses the caller

        // Act
        var cut = Render(builder =>
        {
            builder.OpenComponent(0, page);
            builder.CloseComponent();
        });

        // Assert
        Assert.Equal((string.Empty, 0), (cut.Markup, ApiCalls));
    }

    [Fact]
    public void AuthenticationStateChanged_PolicyRefusesTheCaller_ForcesALoadOfThePage()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        var cut = Render<SubscriptionListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        var address = navigation.Uri;
        Refuses(authorization); // the policy refuses the new state

        // Act
        Caller.SetAuthorized("admin");

        // Assert
        cut.WaitForAssertion(() => Assert.Equal([(address, true)], navigation.History.Select(static load => (load.Uri, load.Options.ForceLoad))));
    }

    [Fact]
    public void AuthenticationStateChanged_PolicyAdmitsTheCaller_DoesNothing()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        var cut = Render<SubscriptionListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();

        // Act
        Caller.SetAuthorized("other admin");

        // Assert
        cut.WaitForAssertion(() => authorization.Received(1).AuthorizeAsync(
            Arg.Is<ClaimsPrincipal>(static user => user.Identity!.Name == "other admin"), Arg.Any<object?>(), AdminUIPolicy.Name));
        Assert.Empty(navigation.History);
    }

    [Theory]
    [MemberData(nameof(PageRows))]
    public async Task Dispose_AfterTheDispose_AChangeAsksNoPolicy(Type page)
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        Refuses(authorization); // a refused caller runs no lifecycle method of the page, so the page needs no parameter
        Render(builder =>
        {
            builder.OpenComponent(0, page);
            builder.CloseComponent();
        });
        await DisposeComponentsAsync();
        authorization.ClearReceivedCalls();

        // Act
        Caller.SetAuthorized("other admin");

        // Assert
        await authorization.DidNotReceiveWithAnyArgs().AuthorizeAsync(default!, default, default(string)!);
    }

    /// <summary>A policy service that admits each caller, in place of the fake of bUnit, so a test counts the checks and changes the answer.</summary>
    private IAuthorizationService APolicyThatAdmits()
    {
        var authorization = Substitute.For<IAuthorizationService>();
        authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), AdminUIPolicy.Name).Returns(Task.FromResult(AuthorizationResult.Success()));
        Services.AddSingleton(authorization);
        return authorization;
    }

    private static void Refuses(IAuthorizationService authorization) =>
        authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), AdminUIPolicy.Name).Returns(Task.FromResult(AuthorizationResult.Failed()));
}
