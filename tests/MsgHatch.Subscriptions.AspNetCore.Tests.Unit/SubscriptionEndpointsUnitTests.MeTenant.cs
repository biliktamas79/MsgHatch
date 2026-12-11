using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>
/// The known tenant of the <c>/me</c> routes (D502): with a tenant source, a route asks it for the tenant of
/// <c>CurrentTenant</c> before a keyed resolve, as a management route does for <c>tenantId</c> (D370).
/// </summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private static readonly TenantId _unknown = new("t9");

    [Fact]
    public async Task Me_TenantThatTheSourceDoesNotKnow_Gives404AndResolvesNoTenantService()
    {
        // Arrange
        var madeFor = new List<object?>();
        var source = ASourceWithOnly(EndpointHost.T2);
        await using var host = await EndpointHost.StartAsync(EndpointHost.WithSignedInUser, services: services =>
        {
            services.AddSingleton(source);
            services.AddKeyedSingleton<ISubscriptionQueries>(KeyedService.AnyKey, (_, key) =>
            {
                madeFor.Add(key);
                return Substitute.For<ISubscriptionQueries>();
            });
        });

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/me", user: "1", tenant: _unknown.Value));

        // Assert
        Assert.Equal(((404, "NotFound"), 0), (problem, madeFor.Count));
        await source.Received(1).ContainsAsync(_unknown, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Me_TenantThatTheSourceKnows_Runs()
    {
        // Arrange
        var source = ASourceWithOnly(EndpointHost.T2);
        await using var host = await EndpointHost.StartAsync(EndpointHost.WithSignedInUser, services: services => services.AddSingleton(source));
        var query = new SubscriptionQuery { User = new UserId("1"), Level = SubscriptionLevel.User };
        host.T2Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S6], Next: null)));

        // Act
        using var response = await host.GetAsync("/subscriptions/me", user: "1", tenant: EndpointHost.T2.Value);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, $$"""{"items":[{{ExpectedJson.S6}}],"next":null}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await source.Received(1).ContainsAsync(EndpointHost.T2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Me_NullTenant_AsksNoSource()
    {
        // Arrange
        var source = ASourceWithOnly(EndpointHost.T2);
        await using var host = await EndpointHost.StartAsync(EndpointHost.WithSignedInUser, services: services => services.AddSingleton(source));
        var query = new SubscriptionQuery { User = new UserId("1"), Level = SubscriptionLevel.User };
        host.Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S6], Next: null)));

        // Act
        using var response = await host.GetAsync("/subscriptions/me", user: "1"); // CurrentTenant gives null

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await source.DidNotReceiveWithAnyArgs().ContainsAsync(default, Ct);
    }

    [Fact]
    public async Task Me_ErrorOfTheSource_GivesThatError()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync(
            EndpointHost.WithSignedInUser,
            services: static services => services.AddSingleton(ASourceThatFails(new Failure(FailureTypes.Unavailable, "The tenant database is down."))));

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync("/subscriptions/me", user: "1", tenant: EndpointHost.T2.Value));

        // Assert
        Assert.Equal(((503, "Unavailable"), 0), (problem, host.T2Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task Me_HostWithNoTenantSource_AsksNothing()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync(EndpointHost.WithSignedInUser);
        var query = new SubscriptionQuery { User = new UserId("1"), Level = SubscriptionLevel.User };
        host.T2Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S6], Next: null)));

        // Act
        using var response = await host.GetAsync("/subscriptions/me", user: "1", tenant: EndpointHost.T2.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await host.T2Manager.Received(1).GetSubscriptionsAsync(query, Arg.Any<CancellationToken>());
    }
}
