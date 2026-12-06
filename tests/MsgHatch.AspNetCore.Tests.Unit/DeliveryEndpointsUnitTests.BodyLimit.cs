using System.Net;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>
/// The body limit of 64 KiB of the 3 delivery route groups (D478). Only a host on Kestrel applies it. The content group has
/// only <c>GET</c> routes, so its test reads the metadata.
/// </summary>
public sealed partial class DeliveryEndpointsUnitTests
{
    [Theory]
    [InlineData("/delivery/inbox/retry", """{"status":"Failed","includeTest":false""", 65536, false, 1)]
    [InlineData("/delivery/inbox/retry", """{"status":"Failed","includeTest":false""", 65537, true, 0)]
    [InlineData("/delivery/channels/Test/pause", """{"note":null""", 65536, false, 1)]
    [InlineData("/delivery/channels/Test/pause", """{"note":null""", 65537, true, 0)]
    public async Task DeliveryGroups_BodySize_Gives413OnlyAboveTheLimitOf64KiB_D478(string path, string start, int bytes, bool tooLarge, int calls)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        await using var host = await RouteGroupHost.StartAsync(
            MapDeliveryGroups, services => AddDelivery(services, queries, commands), admitEachCaller: true, onKestrel: true);
        using var request = RouteGroupHost.BodyOfSize("POST", path, start, bytes);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (path, bytes, tooLarge, calls),
            (path, bytes, response.StatusCode == HttpStatusCode.RequestEntityTooLarge, commands.ReceivedCalls().Count()));
    }

    [Fact]
    public void MapMsgHatchDeliveryContent_EachRoute_HasTheBodyLimitOf64KiB_D478()
    {
        // Act
        var limits = RouteGroupHost.BodyLimitsOf(static routes => routes.MapMsgHatchDeliveryContent());

        // Assert
        Assert.Equal([65536L], limits);
    }
}
