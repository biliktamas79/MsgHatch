using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The authorization of the template route group (D474), with a default policy that refuses each caller.</summary>
public sealed partial class TemplateEndpointsUnitTests
{
    public static TheoryData<string, string> TemplateRows => RouteGroupHost.RowsOf(static routes => routes.MapMsgHatchTemplates());

    [Theory]
    [MemberData(nameof(TemplateRows))]
    public async Task MapMsgHatchTemplates_CallerThatThePolicyRefuses_GivesNoRoute(string method, string path)
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTemplates(), services => AddTemplates(services, management));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((method, path, HttpStatusCode.Forbidden, 0), (method, path, response.StatusCode, management.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchTemplates_AllowAnonymousOnTheGroup_ServesTheRoute()
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        management.GetTemplatesAsync(Arg.Any<TemplateQuery>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateEntry>>.ForValue([])));
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTemplates().AllowAnonymous(), services => AddTemplates(services, management));

        // Act
        using var response = await host.Client.GetAsync("/templates", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    private static void AddTemplates(IServiceCollection services, ITemplateManagement management)
    {
        services.AddKeyedSingleton<ITemplateQueries>(TenantKey.None, management);
        services.AddKeyedSingleton<ITemplateCommands>(TenantKey.None, management);
    }
}
