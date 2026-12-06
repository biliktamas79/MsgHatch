using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The authorization of the traffic hub of <c>MapMsgHatchTraffic</c> (D474), with a default policy that refuses each caller.</summary>
public sealed class TrafficEndpointsUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> TrafficRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchTraffic(), static services => services.AddSignalR());

    [Theory]
    [MemberData(nameof(TrafficRows))]
    public async Task MapMsgHatchTraffic_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var queries = Substitute.For<ITrafficQueries>();
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTraffic(), services => AddTraffic(services, queries));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((method, path, HttpStatusCode.Forbidden, 0), (method, path, response.StatusCode, queries.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchTraffic_AllowAnonymousOnTheHub_ServesTheNegotiation()
    {
        // Arrange
        var queries = Substitute.For<ITrafficQueries>();
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTraffic().AllowAnonymous(), services => AddTraffic(services, queries));

        // Act
        using var response = await host.Client.PostAsync("/hubs/traffic/negotiate?negotiateVersion=1", content: null, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static void AddTraffic(IServiceCollection services, ITrafficQueries queries)
    {
        services.AddSignalR();
        services.AddSingleton(queries);
    }
}
