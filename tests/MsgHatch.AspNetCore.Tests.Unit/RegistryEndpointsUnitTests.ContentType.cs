using System.Net;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>
/// The check of the JSON content type in the filter of the registry route group (D487): also the channel check, a
/// <c>POST</c> with no body, and a <c>DELETE</c> only when it has a body.
/// </summary>
public sealed partial class RegistryEndpointsUnitTests
{
    public static TheoryData<string, string, string> RegistryNotJsonRows => RouteGroupHost.NotJsonRowsOf(static routes => routes.MapMsgHatchRegistry());

    [Theory]
    [MemberData(nameof(RegistryNotJsonRows))]
    public async Task MapMsgHatchRegistry_PostOrPutWithNoJsonContentType_Gives415AndCallsNoService(string method, string path, string body)
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await StartAdmittedAsync(queries, commands);
        using var request = RouteGroupHost.NotJsonRequestOf(method, path, body);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, body, HttpStatusCode.UnsupportedMediaType, 0),
            (method, path, body, response.StatusCode, queries.ReceivedCalls().Count() + commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task CheckChannel_TextContentType_Gives415AndCallsNoCommand()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await StartAdmittedAsync(queries, commands);
        using var request = RouteGroupHost.NotJsonRequestOf("POST", "/registry/channels/Sms/check", RouteGroupHost.TextBody); // a form of another site

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task ResetChannel_DeleteWithATextBody_Gives415AndCallsNoCommand()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await StartAdmittedAsync(queries, commands);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", "/registry/channels/Sms", RouteGroupHost.TextBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, commands.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task ResetChannel_DeleteWithNoBody_CallsTheCommand()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await StartAdmittedAsync(queries, commands);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", "/registry/channels/Sms", RouteGroupHost.NoBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await commands.Received(1).ResetChannelAsync(new ChannelId("Sms"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetChannel_DeleteOnAServerWithNoBodyDetection_Gives415AndCallsNoCommand()
    {
        // Arrange
        var (queries, commands) = (Substitute.For<IRegistryQueries>(), Substitute.For<IRegistryCommands>());
        await using var host = await StartAdmittedAsync(queries, commands);

        // Act
        var status = await host.SendWithNoBodyDetectionAsync("DELETE", "/registry/channels/Sms");

        // Assert
        Assert.Equal((415, 0), (status, commands.ReceivedCalls().Count()));
    }

    private static Task<RouteGroupHost> StartAdmittedAsync(IRegistryQueries queries, IRegistryCommands commands) =>
        RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchRegistry(), services => AddRegistry(services, queries, commands), admitEachCaller: true);
}
