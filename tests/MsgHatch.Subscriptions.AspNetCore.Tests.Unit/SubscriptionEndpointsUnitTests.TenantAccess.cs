using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private const string _caller = "admin1";

    public static TheoryData<string, string> RefusedTenantRows => new()
    {
        { "a tenant", "/subscriptions/channels?tenantId=t2" },
        { "no tenant", "/subscriptions/channels" },
    };

    public static TheoryData<string, string, string?> AllowedTenantRows => new()
    {
        { "a tenant", "/subscriptions/channels?tenantId=t2", "t2" },
        { "no tenant", "/subscriptions/channels", null },
    };

    [Fact]
    public async Task GetChannels_TenantIdWithNoCanAccess_Gives403RejectedAndCallsNoManager_D369()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/channels?tenantId=t2"));

        // Assert
        Assert.Equal(((403, "Rejected"), 0, 0), (problem, host.T2Manager.ReceivedCalls().Count(), host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(RefusedTenantRows))]
    public async Task GetChannels_CanAccessThatRefuses_Gives403RejectedAndCallsNoManager_D369(string row, string path)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync(configure: static o => o.CanAccess = static (_, _, _) => ValueTask.FromResult(false));

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync(path));

        // Assert
        Assert.Equal(
            (row, (403, "Rejected"), 0),
            (row, problem, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(AllowedTenantRows))]
    public async Task GetChannels_CanAccessThatAllows_Gives200AndGivesTheCallerAndTheTenantToTheFunction_D369(string row, string path, string? tenant)
    {
        // Arrange
        var asked = new List<(string?, TenantId?)>();
        await using var host = await EndpointHost.StartAsync(configure: o => o.CanAccess = (caller, tenant, _) =>
        {
            asked.Add((caller.FindFirst(EndpointHost.UserHeader)?.Value, tenant));
            return ValueTask.FromResult(true);
        });
        host.T2Manager.GetChannelsAsync(Ct).ReturnsForAnyArgs(EndpointHost.Success<IReadOnlyList<ChannelDescriptor>>([]));
        host.Manager.GetChannelsAsync(Ct).ReturnsForAnyArgs(EndpointHost.Success<IReadOnlyList<ChannelDescriptor>>([]));
        (string?, TenantId?) expected = (_caller, tenant is null ? null : new TenantId(tenant));

        // Act
        var response = await host.GetAsync(path, user: _caller);

        // Assert
        Assert.Equal((row, 200), (row, (int)response.StatusCode));
        Assert.Equal([expected], asked);
    }

    [Fact]
    public async Task GetChannels_TenantIdThatIsNotValid_Gives400AndAsksNoFunction_D369()
    {
        // Arrange
        var asked = 0;
        await using var host = await EndpointHost.StartAsync(configure: o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/channels?tenantId=%01"));

        // Assert
        Assert.Equal(((400, "ValidationFailed"), 0, 0), (problem, asked, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task Verify_TenantIdWithNoCanAccess_Gives403RejectedAndCallsNoVerifier_D369()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();

        // Act
        var problem = await EndpointHost.ProblemOf(await host.SendAsync(HttpMethod.Post, "/subscriptions/verification?tenantId=t2", _verificationBody));

        // Assert
        Assert.Equal(((403, "Rejected"), 0, 0), (problem, host.T2Verifier.ReceivedCalls().Count(), host.Verifier.ReceivedCalls().Count()));
    }
}
