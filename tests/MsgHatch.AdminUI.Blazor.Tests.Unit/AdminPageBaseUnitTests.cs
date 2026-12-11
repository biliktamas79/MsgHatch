using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Traffic;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>
/// The policy check of each routable page of the package before its first read (D486): a caller that the policy refuses
/// gets an empty page, and the page calls no query and no command.
/// </summary>
public sealed class AdminPageBaseUnitTests : RegistryPageContext
{
    private readonly ITrafficQueries _traffic = Substitute.For<ITrafficQueries>();

    public AdminPageBaseUnitTests() => Services.AddKeyedSingleton(TenantKey.None, _traffic);

    public static TheoryData<Type> PageRows { get; } =
    [
        typeof(ChannelListPage),
        typeof(ChannelViewPage),
        typeof(ChannelEditPage),
        typeof(MessageTypeListPage),
        typeof(MessageTypeEditPage),
        typeof(OutboxListPage),
        typeof(OutgoingMessagePage),
        typeof(InboxListPage),
        typeof(ReceivedMessagePage),
        typeof(TrafficPage),
        typeof(LiveTrafficPage),
        typeof(TenantListPage),
        typeof(TenantEditPage),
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
        Assert.Equal((string.Empty, 0, 0), (cut.Markup, ApiCalls, _traffic.ReceivedCalls().Count()));
    }

    [Fact]
    public void Render_AdmittedCaller_ReadsTheChannelsAndShowsTheirRows()
    {
        // Act
        var cut = Render<ChannelListPage>();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("tbody tr").Count));
        Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A host of an interactive render has an authentication state, but the authorization services come only from
    /// <c>AddAuthorization</c>. The test keeps the state, because the root component of bUnit also reads it.
    /// </summary>
    [Fact]
    public void Render_HostWithNoAuthorizationServices_ThrowsAndCallsNoApi()
    {
        // Arrange
        Services.RemoveAll<IAuthorizationService>();

        // Act
        var exception = Record.Exception(() => Render<ChannelListPage>());

        // Assert
        Assert.Equal((typeof(InvalidOperationException), 0), (exception?.GetType(), ApiCalls));
    }

    [Fact]
    public void SetParametersAsync_PolicyThatRefusesTheCallerAfterTheFirstRender_ReadsNoMore()
    {
        // Arrange
        var cut = Render<ChannelViewPage>(parameters => parameters.Add(page => page.ChannelName, Email.Name));
        cut.WaitForAssertion(() => Assert.Equal(Email.Name, cut.Find("[data-field=id]").TextContent.Trim()));
        var callsOfTheFirstRender = ApiCalls;
        Caller.SetPolicies(); // the caller loses the policy

        // Act
        cut.Render(parameters => parameters.Add(page => page.ChannelName, Sms.Name));

        // Assert
        Assert.Equal(callsOfTheFirstRender, ApiCalls);
    }

    [Fact]
    public void AuthenticationStateChanged_PolicyRefusesTheCaller_ForcesALoadOfThePage()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        var cut = Render<ChannelListPage>();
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
        var cut = Render<ChannelListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();

        // Act
        Caller.SetAuthorized("other admin");

        // Assert
        cut.WaitForAssertion(() => authorization.Received(1).AuthorizeAsync(
            Arg.Is<ClaimsPrincipal>(static user => user.Identity!.Name == "other admin"), Arg.Any<object?>(), AdminUIPolicy.Name));
        Assert.Empty(navigation.History);
    }

    [Fact]
    public void AuthenticationStateChanged_RefusedCallerOfAPageThatIsEmptyForARefusedCaller_ForcesNoLoad_D528()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        Refuses(authorization); // the first check refuses the caller, so the page is empty
        var cut = Render<ChannelListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();

        // Act
        Caller.SetAuthorized("other user");

        // Assert
        cut.WaitForAssertion(() => authorization.Received(1).AuthorizeAsync(
            Arg.Is<ClaimsPrincipal>(static user => user.Identity!.Name == "other user"), Arg.Any<object?>(), AdminUIPolicy.Name));
        Assert.Empty(navigation.History);
    }

    [Fact]
    public void AuthenticationStateChanged_SecondRefusedChange_ForcesNoSecondLoad_D528()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        var cut = Render<ChannelListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        Refuses(authorization);
        Caller.SetAuthorized("refused user");
        cut.WaitForAssertion(() => Assert.Single(navigation.History));

        // Act
        Caller.SetAuthorized("other refused user");

        // Assert
        cut.WaitForAssertion(() => authorization.Received(1).AuthorizeAsync(
            Arg.Is<ClaimsPrincipal>(static user => user.Identity!.Name == "other refused user"), Arg.Any<object?>(), AdminUIPolicy.Name));
        Assert.Single(navigation.History);
    }

    [Fact]
    public async Task AuthenticationStateChanged_StateThatEndsAfterTheDispose_AsksNoPolicyAndForcesNoLoad_D528()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        Render<ChannelListPage>();
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        Caller.SetAuthorizing(); // the handler of the page waits for the new state
        await DisposeComponentsAsync();
        authorization.ClearReceivedCalls();
        Refuses(authorization);

        // Act
        Caller.SetAuthorized("refused user");
        await Renderer.Dispatcher.InvokeAsync(static () => { }); // the handler continues on the dispatcher, so this call ends after it

        // Assert
        await authorization.DidNotReceiveWithAnyArgs().AuthorizeAsync(default!, default, default(string)!);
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

    [Fact]
    public async Task AuthenticationStateChanged_PolicyThatThrows_GivesTheExceptionToTheRenderer()
    {
        // Arrange
        var authorization = APolicyThatAdmits();
        Render<ChannelListPage>();
        var thrown = new InvalidOperationException("The policy failed.");
        authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), AdminUIPolicy.Name).Returns(Task.FromException<AuthorizationResult>(thrown));

        // Act
        Caller.SetAuthorized("admin");

        // Assert
        Assert.True(Renderer.UnhandledException.IsCompleted); // the fakes complete at once, so the dispatch of the exception ends in the Act
        Assert.Same(thrown, await Renderer.UnhandledException);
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
