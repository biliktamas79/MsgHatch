using System.Net;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The body limit of 64 KiB of the tenant route group (D478). Only a host on Kestrel applies it.</summary>
public sealed partial class TenantEndpointsUnitTests
{
    [Theory]
    [InlineData(65536, false, 1)]
    [InlineData(65537, true, 0)]
    public async Task SaveTenant_BodySize_Gives413OnlyAboveTheLimitOf64KiB_D478(int bytes, bool tooLarge, int calls)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<ITenantQueries>(), Substitute.For<ITenantCommands>());
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchTenants(), services => AddTenants(services, queries, commands), admitEachCaller: true, onKestrel: true);
        using var request = RouteGroupHost.BodyOfSize("PUT", "/tenants/acme", """{"revision":0""", bytes);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (bytes, tooLarge, calls), (bytes, response.StatusCode == HttpStatusCode.RequestEntityTooLarge, commands.ReceivedCalls().Count()));
    }
}
