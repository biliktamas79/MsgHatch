using System.Net;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>
/// The check of the JSON content type in the filter of the template route group (D487): a <c>DELETE</c> only when it has a
/// body.
/// </summary>
public sealed partial class TemplateEndpointsUnitTests
{
    private const string _templatePath = "/templates/Requests/en/subject/PlainText";

    public static TheoryData<string, string, string> TemplateNotJsonRows => RouteGroupHost.NotJsonRowsOf(static routes => routes.MapMsgHatchTemplates());

    [Theory]
    [MemberData(nameof(TemplateNotJsonRows))]
    public async Task MapMsgHatchTemplates_PostOrPutWithNoJsonContentType_Gives415AndCallsNoManager(string method, string path, string body)
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        await using var host = await StartAdmittedAsync(management);
        using var request = RouteGroupHost.NotJsonRequestOf(method, path, body);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (method, path, body, HttpStatusCode.UnsupportedMediaType, 0),
            (method, path, body, response.StatusCode, management.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task DeleteTemplate_TextBody_Gives415AndCallsNoManager()
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        await using var host = await StartAdmittedAsync(management);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", _templatePath, RouteGroupHost.TextBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task DeleteTemplate_NoBody_CallsTheManager()
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        await using var host = await StartAdmittedAsync(management);
        using var request = RouteGroupHost.NotJsonRequestOf("DELETE", _templatePath, RouteGroupHost.NoBody);

        // Act
        using var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NoContent, 1), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    private static Task<RouteGroupHost> StartAdmittedAsync(ITemplateManagement management) =>
        RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTemplates(), services => AddTemplates(services, management), admitEachCaller: true);
}
