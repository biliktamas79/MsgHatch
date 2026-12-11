using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The authorization of the delivery route groups (D474), with a default policy that refuses each caller.</summary>
public sealed partial class DeliveryEndpointsUnitTests
{
    public static TheoryData<string, string> DeliveryRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchDelivery());

    public static TheoryData<string, string> DeliveryContentRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchDeliveryContent());

    public static TheoryData<string, string> DeliveryGlobalRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchDeliveryGlobal());

    [Theory]
    [MemberData(nameof(DeliveryRows))]
    public async Task MapMsgHatchDelivery_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchDelivery(), services => AddDelivery(services, queries, commands));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(DeliveryContentRows))]
    public async Task MapMsgHatchDeliveryContent_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchDeliveryContent(), services => AddDelivery(services, queries, commands));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(DeliveryGlobalRows))]
    public async Task MapMsgHatchDeliveryGlobal_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchDeliveryGlobal(), services => AddDelivery(services, queries, commands));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, HttpStatusCode.Forbidden, 0),
            (method, path, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchDeliveryGlobal_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        commands.DeleteTestDataAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<DeletedMessages>.ForValue(new DeletedMessages(0, 0))));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchDeliveryGlobal().AllowAnonymous(), services => AddDelivery(services, queries, commands));

        // Act
        using var response = await host.Client.DeleteAsync("/delivery/test-data", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchDelivery_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchDelivery().AllowAnonymous(), services => AddDelivery(services, queries, commands));

        // Act
        using var response = await host.Client.GetAsync("/delivery/channels", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, queries.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchDeliveryContent_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IDeliveryQueries>(), Substitute.For<IDeliveryCommands>());
        queries.GetReceivedContentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<MessageContent>.ForValue(new MessageContent(_id, "{}"))));
        await using var host = await RouteGroupHost.StartAsync(
            static routes => routes.MapMsgHatchDeliveryContent().AllowAnonymous(), services => AddDelivery(services, queries, commands));

        // Act
        using var response = await host.Client.GetAsync($"/delivery/inbox/{_id}/content", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, queries.ReceivedCalls().Count()));
    }

    private static void AddDelivery(IServiceCollection services, IDeliveryQueries queries, IDeliveryCommands commands)
    {
        services.AddKeyedSingleton(TenantKey.None, queries);
        services.AddKeyedSingleton(TenantKey.None, commands);
    }
}
