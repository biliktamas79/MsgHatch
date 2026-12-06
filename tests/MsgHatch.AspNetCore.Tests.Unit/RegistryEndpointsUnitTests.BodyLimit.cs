using System.Net;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The body limit of 64 KiB of the registry route group (D478). Only a host on Kestrel applies it.</summary>
public sealed partial class RegistryEndpointsUnitTests
{
    [Theory]
    [InlineData(65536, false, 1)]
    [InlineData(65537, true, 0)]
    public async Task SaveChannel_BodySize_Gives413OnlyAboveTheLimitOf64KiB_D478(int bytes, bool tooLarge, int calls)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchRegistry(), services => AddRegistry(services, queries, commands), admitEachCaller: true, onKestrel: true);
        using var request = RouteGroupHost.BodyOfSize("PUT", "/registry/channels/Test", """{"enabled":true,"revision":0""", bytes);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (bytes, tooLarge, calls), (bytes, response.StatusCode == HttpStatusCode.RequestEntityTooLarge, commands.ReceivedCalls().Count()));
    }
}
