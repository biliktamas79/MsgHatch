using System.Net;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The check of the JSON content type in the filter of each delivery route group (D487).</summary>
public sealed partial class DeliveryEndpointsUnitTests
{
    public static TheoryData<string, string, string> DeliveryNotJsonRows => RouteGroupHost.NotJsonRowsOf(MapDeliveryGroups);

    [Theory]
    [MemberData(nameof(DeliveryNotJsonRows))]
    public async Task DeliveryGroups_PostOrPutWithNoJsonContentType_Gives415AndCallsNoService(string method, string path, string body)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        await using var host = await RouteGroupHost.StartAsync(MapDeliveryGroups, services => AddDelivery(services, queries, commands), admitEachCaller: true);
        using var request = RouteGroupHost.NotJsonRequestOf(method, path, body);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, body, HttpStatusCode.UnsupportedMediaType, 0),
            (method, path, body, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    private static void MapDeliveryGroups(IEndpointRouteBuilder routes)
    {
        routes.MapMsgHatchDelivery();
        routes.MapMsgHatchDeliveryContent();
        routes.MapMsgHatchDeliveryGlobal();
    }
}
