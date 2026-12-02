using System.Net;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class DeliveryEndpointsUnitTests
{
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
            (HttpStatusCode.Forbidden, (int?)Errors.Rejected.Code, 0, 0),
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
            (row, HttpStatusCode.Forbidden, (int?)Errors.Rejected.Code, 0),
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
        host.T2Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
        host.Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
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
            (HttpStatusCode.BadRequest, (int?)Errors.ValidationFailed.Code, 0, 0),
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
            (HttpStatusCode.Forbidden, (int?)Errors.Rejected.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), host.T2Calls.Count()));
    }

    [Fact]
    public async Task Pause_CanAccessThatRefusesEachCaller_Gives204BecauseThePauseActsOnAllTenants_D369()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(configureOverview: static o => o.CanAccess = static (_, _, _) => ValueTask.FromResult(false));

        // Act
        var response = await host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/pause", "{}"), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await host.Commands.Received(1).PauseChannelAsync(TestChannel.Id, null, Arg.Any<CancellationToken>());
    }
}
