using System.Net;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The body limit of 256 KiB of the 2 subscription route groups (D478). Only a host on Kestrel applies it.</summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    [Theory]
    [InlineData("/subscriptions/verification", """{"testUsers":["1"],"languages":["en"]""", 262144, false, 1)]
    [InlineData("/subscriptions/verification", """{"testUsers":["1"],"languages":["en"]""", 262145, true, 0)]
    [InlineData("/subscriptions/me", """{"messageType":"A","kind":"OptOut","mandatory":false""", 262144, false, 1)]
    [InlineData("/subscriptions/me", """{"messageType":"A","kind":"OptOut","mandatory":false""", 262145, true, 0)]
    public async Task SubscriptionGroups_BodySize_Gives413OnlyAboveTheLimitOf256KiB_D478(string path, string start, int bytes, bool tooLarge, int calls)
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await RouteGroupHost.StartAsync(
            MapSubscriptionGroups, services => AddSubscriptions(services, management, verifier), admitEachCaller: true, onKestrel: true);
        using var request = RouteGroupHost.BodyOfSize("POST", path, start, bytes);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (path, bytes, tooLarge, calls),
            (path, bytes, response.StatusCode == HttpStatusCode.RequestEntityTooLarge,
                management.ReceivedCalls().Count() + verifier.ReceivedCalls().Count()));
    }
}
