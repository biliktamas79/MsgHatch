using System.Net;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>
/// The check of the JSON content type in the filter of the 2 subscription route groups (D487): a <c>DELETE</c> only when it
/// has a body.
/// </summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private const string _deletePath = "/subscriptions/00000000-0000-0000-0000-000000000001";

    public static TheoryData<string, string, string> SubscriptionNotJsonRows => RouteGroupHost.NotJsonRowsOf(MapSubscriptionGroups);

    [Theory]
    [MemberData(nameof(SubscriptionNotJsonRows))]
    public async Task SubscriptionGroups_PostOrPutWithNoJsonContentType_Gives415AndCallsNoService(string method, string path, string body)
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await StartAdmittedAsync(management, verifier);
        using var request = RouteGroupHost.NotJsonRequestOf(method, path, body);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, body, HttpStatusCode.UnsupportedMediaType, 0),
            (method, path, body, response.StatusCode, management.ReceivedCalls().Count() + verifier.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task Delete_TextBody_Gives415AndCallsNoManager()
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await StartAdmittedAsync(management, verifier);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", _deletePath, RouteGroupHost.TextBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task Delete_NoBody_CallsTheManager()
    {
        // Arrange
        var (management, verifier) = (Substitute.For<ISubscriptionManagement>(), Substitute.For<IRoutingVerifier>());
        await using var host = await StartAdmittedAsync(management, verifier);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", _deletePath, RouteGroupHost.NoBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await management.Received(1).DeleteAsync(Guid.Parse("00000000-0000-0000-0000-000000000001"), Arg.Any<CancellationToken>());
    }

    private static Task<RouteGroupHost> StartAdmittedAsync(ISubscriptionManagement management, IRoutingVerifier verifier) =>
        RouteGroupHost.StartAsync(MapSubscriptionGroups, services => AddSubscriptions(services, management, verifier), admitEachCaller: true);

    private static void MapSubscriptionGroups(IEndpointRouteBuilder routes)
    {
        routes.MapMsgHatchSubscriptions();
        routes.MapMsgHatchMySubscriptions(SignedInUserOne);
    }
}
