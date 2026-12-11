using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class TemplateEndpointsUnitTests
{
    public static TheoryData<string, string, HttpStatusCode> SourceTenantRows => new()
    {
        { "a tenant of the source", "t2", HttpStatusCode.OK },
        { "a tenant that the source does not list", "t3", HttpStatusCode.NotFound },
    };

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
            (HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0, 0),
            (response.StatusCode, (await ProblemOf(response)).FailureType?.Code, host.T2Manager.ReceivedCalls().Count(), host.Manager.ReceivedCalls().Count()));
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
            (row, HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0),
            (row, response.StatusCode, (await ProblemOf(response)).FailureType?.Code, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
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

    [Theory]
    [MemberData(nameof(SourceTenantRows))]
    public async Task GetTemplates_TenantSourceOfTheHost_GivesTheStatusOfTheRowAndMakesNoServiceForAnUnknownTenant_D370(
        string row, string tenant, HttpStatusCode expected)
    {
        // Arrange
        var madeFor = new List<object?>();
        var source = ASourceWithOnly(TemplateEndpointHost.T2);
        await using var host = await TemplateEndpointHost.StartAsync(TemplateEndpointHost.AllowEachTenant, services =>
        {
            services.AddSingleton(source);
            services.AddKeyedSingleton<ITemplateQueries>(KeyedService.AnyKey, (_, key) =>
            {
                madeFor.Add(key);
                return Substitute.For<ITemplateQueries>();
            });
        });

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", $"/templates?tenantId={tenant}", null), Ct);

        // Assert
        Assert.Equal((row, expected, 0), (row, response.StatusCode, madeFor.Count));
        await source.Received(1).ContainsAsync(new TenantId(tenant), Arg.Any<CancellationToken>());
        await source.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTemplates_TenantSourceThatFails_Gives503AndCallsNoManager_D370()
    {
        // Arrange
        await using var host = await TemplateEndpointHost.StartAsync(
            TemplateEndpointHost.AllowEachTenant,
            static services => services.AddSingleton(ASourceThatFails(new Failure(FailureTypes.Unavailable, "The tenant database is down."))));

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", "/templates?tenantId=t2", null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, (int?)FailureTypes.Unavailable.Code, 0),
            (response.StatusCode, (await ProblemOf(response)).FailureType?.Code, host.T2Manager.ReceivedCalls().Count()));
    }

    private static ITenantSource ASourceWithOnly(TenantId tenant)
    {
        var source = Substitute.For<ITenantSource>();
        source.ContainsAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(false)));
        source.ContainsAsync(tenant, Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));
        return source;
    }

    private static ITenantSource ASourceThatFails(Failure error)
    {
        var source = Substitute.For<ITenantSource>();
        source.ContainsAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForFailure(error)));
        return source;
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
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (response.StatusCode, (await ProblemOf(response)).FailureType?.Code, asked, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task GetTemplates_RepeatedTenantId_Gives400AndAsksNoFunction_D385()
    {
        // Arrange
        var asked = 0;
        await using var host = await TemplateEndpointHost.StartAsync(o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var response = await host.Client.SendAsync(RequestOf("GET", "/templates?tenantId=t2&tenantId=t3", null), Ct); // two tenantId values

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (response.StatusCode, (await ProblemOf(response)).FailureType?.Code, asked, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }
}
