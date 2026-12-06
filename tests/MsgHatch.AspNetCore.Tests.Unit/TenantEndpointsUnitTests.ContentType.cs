using System.Net;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The check of the JSON content type in the filter of the tenant route group (D487).</summary>
public sealed partial class TenantEndpointsUnitTests
{
    public static TheoryData<string, string, string> TenantNotJsonRows => RouteGroupHost.NotJsonRowsOf(static routes => routes.MapMsgHatchTenants());

    [Theory]
    [MemberData(nameof(TenantNotJsonRows))]
    public async Task MapMsgHatchTenants_PostOrPutWithNoJsonContentType_Gives415AndCallsNoService(string method, string path, string body)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<ITenantQueries>(), Substitute.For<ITenantCommands>());
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchTenants(), services => AddTenants(services, queries, commands), admitEachCaller: true);
        using var request = RouteGroupHost.NotJsonRequestOf(method, path, body);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, body, HttpStatusCode.UnsupportedMediaType, 0),
            (method, path, body, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }
}
