using System.Net;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class TemplateEndpointsUnitTests
{
    public static TheoryData<string, string> RefusedTenantRows => new()
    {
        { "a tenant", "/templates?tenantId=t2" },
        { "no tenant", "/templates" },
    };

    public static TheoryData<string, string, string?> AllowedTenantRows => new()
    {
        { "a tenant", "/templates?tenantId=t2", "t2" },
        { "no tenant", "/templates", null },
    };

    [Fact]
    public async Task GetTemplates_TenantIdWithNoCanAccess_Gives403RejectedAndCallsNoManager_D369()
    {
        // Arrange
        await using var host = await TemplateEndpointHost.StartAsync();

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", "/templates?tenantId=t2", null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.Forbidden, (int?)Errors.Rejected.Code, 0, 0),
            (response.StatusCode, (await ProblemOf(response)).ErrorType?.Code, host.T2Manager.ReceivedCalls().Count(), host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(RefusedTenantRows))]
    public async Task GetTemplates_CanAccessThatRefuses_Gives403RejectedAndCallsNoManager_D369(string row, string path)
    {
        // Arrange
        await using var host = await TemplateEndpointHost.StartAsync(static o => o.CanAccess = static (_, _, _) => ValueTask.FromResult(false));

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", path, null), Ct);

        // Assert
        Assert.Equal(
            (row, HttpStatusCode.Forbidden, (int?)Errors.Rejected.Code, 0),
            (row, response.StatusCode, (await ProblemOf(response)).ErrorType?.Code, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(AllowedTenantRows))]
    public async Task GetTemplates_CanAccessThatAllows_Gives200AndGivesTheCallerAndTheTenantToTheFunction_D369(string row, string path, string? tenant)
    {
        // Arrange
        var asked = new List<(string?, TenantId?)>();
        await using var host = await TemplateEndpointHost.StartAsync(o => o.CanAccess = (caller, tenant, _) =>
        {
            asked.Add((caller.Identity?.Name, tenant));
            return ValueTask.FromResult(true);
        });
        (string?, TenantId?) expected = (TemplateEndpointHost.CallerName, tenant is null ? null : new TenantId(tenant));

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", path, null), Ct);

        // Assert
        Assert.Equal((row, HttpStatusCode.OK), (row, response.StatusCode));
        Assert.Equal([expected], asked);
    }

    [Fact]
    public async Task GetTemplates_TenantIdThatIsNotValid_Gives400AndAsksNoFunction_D369()
    {
        // Arrange
        var asked = 0;
        await using var host = await TemplateEndpointHost.StartAsync(o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", "/templates?tenantId=%01", null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)Errors.ValidationFailed.Code, 0, 0),
            (response.StatusCode, (await ProblemOf(response)).ErrorType?.Code, asked, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }
}
