using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsgHatch.AdminUI.Tests.Unit.TestTypes;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Traffic;
using NSubstitute;

namespace MsgHatch.AdminUI.Tests.Unit;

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
}
