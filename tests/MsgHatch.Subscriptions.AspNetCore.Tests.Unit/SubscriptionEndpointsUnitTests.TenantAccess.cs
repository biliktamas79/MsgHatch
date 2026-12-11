using MsgHatch.Domain.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The access rule of the host before a route uses the data of a tenant (D369).</summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private const string _caller = "admin1";

    public static TheoryData<string, string, int> SourceTenantRows => new()
    {
        { "a tenant of the source", "t2", 200 },
        { "a tenant that the source does not list", "t3", 404 },
    };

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
    public async Task GetChannels_RepeatedTenantId_Gives400AndAsksNoFunction_D385()
    {
        // Arrange
        var asked = 0;
        await using var host = await EndpointHost.StartAsync(configure: o => o.CanAccess = (_, _, _) =>
        {
            asked++;
            return ValueTask.FromResult(true);
        });

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/channels?tenantId=t2&tenantId=t3")); // two tenantId values

        // Assert
        Assert.Equal(((400, "ValidationFailed"), 0, 0), (problem, asked, host.T2Manager.ReceivedCalls().Count() + host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(SourceTenantRows))]
    public async Task GetChannels_TenantSourceOfTheHost_GivesTheStatusOfTheRowAndMakesNoServiceForAnUnknownTenant_D370(
        string row, string tenant, int expected)
    {
        // Arrange
        var madeFor = new List<object?>();
        var source = ASourceWithOnly(EndpointHost.T2);
        await using var host = await EndpointHost.StartAsync(configure: EndpointHost.AllowEachTenant, services: services =>
        {
            services.AddSingleton(source);
            services.AddKeyedSingleton<ISubscriptionQueries>(KeyedService.AnyKey, (_, key) =>
            {
                madeFor.Add(key);
                return Substitute.For<ISubscriptionQueries>();
            });
        });
        host.T2Manager.GetChannelsAsync(Ct).ReturnsForAnyArgs(EndpointHost.Success<IReadOnlyList<ChannelDescriptor>>([]));

        // Act
        var response = await host.GetAsync($"/subscriptions/channels?tenantId={tenant}");

        // Assert
        Assert.Equal((row, expected, 0), (row, (int)response.StatusCode, madeFor.Count));
        await source.Received(1).ContainsAsync(new TenantId(tenant), Arg.Any<CancellationToken>());
        await source.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetChannels_TenantSourceThatFails_Gives503AndCallsNoManager_D370()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync(
            configure: EndpointHost.AllowEachTenant,
            services: static services => services.AddSingleton(ASourceThatFails(new Failure(FailureTypes.Unavailable, "The tenant database is down."))));

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/channels?tenantId=t2"));

        // Assert
        Assert.Equal(((503, "Unavailable"), 0), (problem, host.T2Manager.ReceivedCalls().Count()));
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
