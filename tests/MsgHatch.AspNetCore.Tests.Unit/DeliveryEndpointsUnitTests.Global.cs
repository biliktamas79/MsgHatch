using System.Net;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The group of the 4 delivery routes that act on all tenants, with its own access rule (D475).</summary>
public sealed partial class DeliveryEndpointsUnitTests
{
    public static TheoryData<string, string, string?, string> GlobalRouteRows => new()
    {
        { "POST", "/delivery/channels/Test/pause", "{}", nameof(IDeliveryCommands.PauseChannelAsync) },
        { "POST", "/delivery/channels/Test/resume", "{}", nameof(IDeliveryCommands.ResumeChannelAsync) },
        { "POST", "/delivery/purge", """{"finishedBeforeUtc":"2030-01-01T00:00:00Z","maxCount":10}""", nameof(IDeliveryCommands.PurgeAsync) },
        { "DELETE", "/delivery/test-data", null, nameof(IDeliveryCommands.DeleteTestDataAsync) },
    };

    [Theory]
    [MemberData(nameof(GlobalRouteRows))]
    public async Task GlobalRoute_CanAccessThatAdmitsOnlyOneTenant_Gives403(string method, string path, string? body, string command)
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(
            configureGlobal: static o => o.CanAccess = static (_, tenant, _) => ValueTask.FromResult(tenant == DeliveryHost.T2));

        // Act
        var response = await host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal(
            (command, HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0, 0),
            (command, response.StatusCode, await ErrorCodeOf(response), host.Calls.Count(), host.T2Calls.Count()));
    }

    [Theory]
    [MemberData(nameof(GlobalRouteRows))]
    public async Task GlobalRoute_NoCanAccess_Runs(string method, string path, string? body, string command)
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync();

        // Act
        await host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal([command], host.Commands.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
    }

    [Theory]
    [MemberData(nameof(GlobalRouteRows))]
    public async Task GlobalRoute_TenantId_Gives400BeforeCanAccess(string method, string path, string? body, string command)
    {
        // Arrange
        var asks = 0;
        await using var host = await DeliveryHost.StartAsync(configureGlobal: o => o.CanAccess = (_, _, _) =>
        {
            Interlocked.Increment(ref asks);
            return ValueTask.FromResult(false);
        });

        // Act
        var response = await host.Client.SendAsync(RequestOf(method, $"{path}?tenantId=t2", body), Ct);

        // Assert
        Assert.Equal(
            (command, HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (command, response.StatusCode, await ErrorCodeOf(response), asks, host.Calls.Count()));
    }

    [Theory]
    [MemberData(nameof(GlobalRouteRows))]
    public async Task GlobalRoute_HostThatMapsOnlyTheOtherGroups_GivesNoRoute(string method, string path, string? body, string command)
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(global: false);

        // Act
        var response = await host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal(
            (command, true, 0),
            (command, response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, host.Calls.Count()));
    }
}
