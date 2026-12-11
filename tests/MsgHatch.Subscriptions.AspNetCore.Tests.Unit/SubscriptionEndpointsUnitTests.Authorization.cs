using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The authorization of the 2 subscription route groups (D474), with a default policy that refuses each caller.</summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    public static TheoryData<string, string> SubscriptionRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchSubscriptions());

    public static TheoryData<string, string> MySubscriptionRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchMySubscriptions(SignedInUserOne));

    [Theory]
    [MemberData(nameof(SubscriptionRows))]
    public async Task MapMsgHatchSubscriptions_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchSubscriptions(), services => AddSubscriptions(services, management, verifier));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, management.ReceivedCalls().Count() + verifier.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(MySubscriptionRows))]
    public async Task MapMsgHatchMySubscriptions_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchMySubscriptions(SignedInUserOne), services => AddSubscriptions(services, management, verifier));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, management.ReceivedCalls().Count() + verifier.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchSubscriptions_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        management.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDescriptor>>.ForValue([])));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchSubscriptions().AllowAnonymous(), services => AddSubscriptions(services, management, verifier));

        // Act
        using var response = await host.Client.GetAsync("/subscriptions/channels", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchMySubscriptions_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        management.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDescriptor>>.ForValue([])));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchMySubscriptions(SignedInUserOne).AllowAnonymous(), services => AddSubscriptions(services, management, verifier));

        // Act
        using var response = await host.Client.GetAsync("/subscriptions/me/channels", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    private static void SignedInUserOne(MySubscriptionEndpointOptions options) => options.CurrentUser = static _ => new UserId("1");

    private static void AddSubscriptions(IServiceCollection services, ISubscriptionManagement management, IRoutingVerifier verifier)
    {
        services.AddScenarioHost(static _ => Substitute.For<ISubscriptionStore>(), static _ => Substitute.For<IRecipientDirectory>());
        services.AddKeyedSingleton<ISubscriptionQueries>(TenantKey.None, management);
        services.AddKeyedSingleton<ISubscriptionCommands>(TenantKey.None, management);
        services.AddKeyedSingleton(TenantKey.None, verifier);
    }
}
