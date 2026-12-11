using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The authorization of the registry route group (D474), with a default policy that refuses each caller.</summary>
public sealed partial class RegistryEndpointsUnitTests
{
    public static TheoryData<string, string> RegistryRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchRegistry());

    [Theory]
    [MemberData(nameof(RegistryRows))]
    public async Task MapMsgHatchRegistry_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchRegistry(), services => AddRegistry(services, queries, commands));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchRegistry_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<RegistryChannel>>.ForValue([])));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchRegistry().AllowAnonymous(), services => AddRegistry(services, queries, commands));

        // Act
        using var response = await host.Client.GetAsync("/registry/channels", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, queries.ReceivedCalls().Count()));
    }

    private static void AddRegistry(IServiceCollection services, IRegistryQueries queries, IRegistryCommands commands)
    {
        services.AddKeyedSingleton(TenantKey.None, queries);
        services.AddKeyedSingleton(TenantKey.None, commands);
    }
}
