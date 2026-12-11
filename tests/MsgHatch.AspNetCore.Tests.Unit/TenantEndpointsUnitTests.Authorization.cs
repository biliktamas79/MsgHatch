using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The authorization of the tenant route group (D474), with a default policy that refuses each caller.</summary>
public sealed partial class TenantEndpointsUnitTests
{
    public static TheoryData<string, string> TenantRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchTenants());

    [Theory]
    [MemberData(nameof(TenantRows))]
    public async Task MapMsgHatchTenants_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<ITenantQueries>(), Substitute.For<ITenantCommands>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTenants(), services => AddTenants(services, queries, commands));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchTenants_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<ITenantQueries>(), Substitute.For<ITenantCommands>());
        queries.GetTenantsAsync(Arg.Any<TenantQuery>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<TenantPage>.ForValue(new TenantPage([], Next: null))));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchTenants().AllowAnonymous(), services => AddTenants(services, queries, commands));

        // Act
        using var response = await host.Client.GetAsync("/tenants", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, queries.ReceivedCalls().Count()));
    }

    private static void AddTenants(IServiceCollection services, ITenantQueries queries, ITenantCommands commands)
    {
        services.AddKeyedSingleton(TenantKey.None, queries);
        services.AddKeyedSingleton(TenantKey.None, commands);
    }
}
