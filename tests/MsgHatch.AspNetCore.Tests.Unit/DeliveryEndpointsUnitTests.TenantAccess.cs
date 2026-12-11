using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class DeliveryEndpointsUnitTests
{
    public static TheoryData<string, string, HttpStatusCode> SourceTenantRows => new()
    {
        { "a tenant of the source", "t2", HttpStatusCode.OK },
        { "a tenant that the source does not list", "t3", HttpStatusCode.NotFound },
    };

    public static TheoryData<string, string> RefusedTenantRows => new()
    {
        { "a tenant", "/delivery/channels?tenantId=t2" },
        { "no tenant", "/delivery/channels" },
    };

    public static TheoryData<string, string, string?> AllowedTenantRows => new()
    {
        { "a tenant", "/delivery/channels?tenantId=t2", "t2" },
        { "no tenant", "/delivery/channels", null },
    };

    [Fact]
    public async Task GetChannels_TenantIdWithNoCanAccess_Gives403RejectedAndCallsNoService_D369()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync();

        // Act
        var response = await host.Client.GetAsync(new Uri("/delivery/channels?tenantId=t2", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0, 0),
            (response.StatusCode, await ErrorCodeOf(response), host.T2Calls.Count(), host.Calls.Count()));
    }

    [Theory]
    [MemberData(nameof(RefusedTenantRows))]
    public async Task GetChannels_CanAccessThatRefuses_Gives403RejectedAndCallsNoService_D369(string row, string path)
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(configureOverview: static o => o.CanAccess = static (_, _, _) => ValueTask.FromResult(false));

        // Act
        var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (row, HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0),
            (row, response.StatusCode, await ErrorCodeOf(response), host.T2Calls.Count() + host.Calls.Count()));
    }

    [Theory]
    [MemberData(nameof(AllowedTenantRows))]
    public async Task GetChannels_CanAccessThatAllows_Gives200AndGivesTheCallerAndTheTenantToTheFunction_D369(string row, string path, string? tenant)
    {
        // Arrange
        var asked = new List<(string?, TenantId?)>();
        await using var host = await DeliveryHost.StartAsync(configureOverview: o => o.CanAccess = (caller, tenant, _) =>
        {
            asked.Add((caller.Identity?.Name, tenant));
            return ValueTask.FromResult(true);
        });
        host.T2Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
        host.Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
        (string?, TenantId?) expected = (DeliveryHost.CallerName, tenant is null ? null : new TenantId(tenant));

        // Act
        var response = await host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        Assert.Equal((row, HttpStatusCode.OK), (row, response.StatusCode));
        Assert.Equal([expected], asked);
    }

    [Fact]
    public async Task GetChannels_TenantIdThatIsNotValid_Gives400AndAsksNoFunction_D369()
    {
        // Arrange
        var asked = 0;
        await using var host = await DeliveryHost.StartAsync(configureOverview: o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var response = await host.Client.GetAsync(new Uri("/delivery/channels?tenantId=%01", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (response.StatusCode, await ErrorCodeOf(response), asked, host.T2Calls.Count() + host.Calls.Count()));
    }

    [Fact]
    public async Task GetChannels_RepeatedTenantId_Gives400AndAsksNoFunction_D385()
    {
        // Arrange
        var asked = 0;
        await using var host = await DeliveryHost.StartAsync(configureOverview: o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var response = await host.Client.GetAsync(new Uri("/delivery/channels?tenantId=t2&tenantId=t3", UriKind.Relative), Ct); // two tenantId values

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (response.StatusCode, await ErrorCodeOf(response), asked, host.T2Calls.Count() + host.Calls.Count()));
    }

    [Fact]
    public async Task GetOutgoingContent_CanAccessOnlyOnTheOverviewGroup_Gives403ForATenantId_D369()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(configureOverview: DeliveryHost.AllowEachTenant);

        // Act
        var response = await host.Client.GetAsync(new Uri($"/delivery/outbox/{_id}/content?tenantId=t2", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), host.T2Calls.Count()));
    }

    [Theory]
    [MemberData(nameof(SourceTenantRows))]
    public async Task GetChannels_TenantSourceOfTheHost_GivesTheStatusOfTheRowAndMakesNoServiceForAnUnknownTenant_D370(
        string row, string tenant, HttpStatusCode expected)
    {
        // Arrange
        var madeFor = new List<object?>();
        var source = ASourceWithOnly(DeliveryHost.T2);
        await using var host = await DeliveryHost.StartAsync(configureOverview: DeliveryHost.AllowEachTenant, services: services =>
        {
            services.AddSingleton(source);
            services.AddKeyedSingleton<IDeliveryQueries>(KeyedService.AnyKey, (_, key) =>
            {
                madeFor.Add(key);
                return Substitute.For<IDeliveryQueries>();
            });
        });
        host.T2Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([])));

        // Act
        var response = await host.Client.GetAsync(new Uri($"/delivery/channels?tenantId={tenant}", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((row, expected, 0), (row, response.StatusCode, madeFor.Count));
        await source.Received(1).ContainsAsync(new TenantId(tenant), Arg.Any<CancellationToken>());
        await source.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetChannels_TenantSourceThatFails_Gives503AndCallsNoService_D370()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(
            configureOverview: DeliveryHost.AllowEachTenant,
            services: static services => services.AddSingleton(ASourceThatFails(new Failure(FailureTypes.Unavailable, "The tenant database is down."))));

        // Act
        var response = await host.Client.GetAsync(new Uri("/delivery/channels?tenantId=t2", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, (int?)FailureTypes.Unavailable.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), host.T2Calls.Count()));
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
    public async Task Pause_CanAccessThatRefusesEachCaller_Gives403AndPausesNothing_D475()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(configureGlobal: static o => o.CanAccess = static (_, _, _) => ValueTask.FromResult(false));

        // Act
        var response = await host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/pause", "{}"), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.Forbidden, (int?)FailureTypes.Rejected.Code, 0), (response.StatusCode, await ErrorCodeOf(response), host.Calls.Count()));
    }
}
