using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>
/// The current tenant of the <c>/me</c> routes (D476, D494): a host with a tenant source must set <c>CurrentTenant</c>, and
/// the check comes at the map.
/// </summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    [Fact]
    public async Task MapMsgHatchMySubscriptions_TenantSourceAndNoCurrentTenant_Throws()
    {
        // Arrange
        await using var app = AppWith(static msgHatch => msgHatch.UseTenantSource(static _ => Substitute.For<ITenantSource>()));

        // Act
        var exception = Record.Exception(() => app.MapMsgHatchMySubscriptions(SignedInUserOne)); // no CurrentTenant

        // Assert
        AssertTheRuleOfTheCurrentTenant(exception);
    }

    [Fact]
    public async Task MapMsgHatchMySubscriptions_TenantSourceAndCurrentTenantThatGivesNull_MapsTheRoutes()
    {
        // Arrange
        await using var app = AppWith(static msgHatch => msgHatch.UseTenantSource(static _ => Substitute.For<ITenantSource>()));
        static void NoTenantOnPurpose(MySubscriptionEndpointOptions options)
        {
            SignedInUserOne(options);
            options.CurrentTenant = static _ => null;
        }

        // Act
        var exception = Record.Exception(() => app.MapMsgHatchMySubscriptions(NoTenantOnPurpose));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task MapMsgHatchMySubscriptions_NoTenantSourceAndNoCurrentTenant_MapsTheRoutes()
    {
        // Arrange
        await using var app = AppWith(static _ => { });

        // Act
        var exception = Record.Exception(() => app.MapMsgHatchMySubscriptions(SignedInUserOne));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public void MapMsgHatchMySubscriptions_ServicesWithNoIsServiceAndNoCurrentTenant_Throws()
    {
        // Arrange
        var routes = Substitute.For<IEndpointRouteBuilder>();
        routes.ServiceProvider.Returns(Substitute.For<IServiceProvider>()); // no IServiceProviderIsService

        // Act
        var exception = Record.Exception(() => routes.MapMsgHatchMySubscriptions(SignedInUserOne));

        // Assert
        AssertTheRuleOfTheCurrentTenant(exception);
    }

    [Fact]
    public async Task Me_TwoUsersWithTheSameIdInTwoTenants_SeeOnlyTheirOwnSubscriptions()
    {
        // Arrange
        var t3 = new TenantId("t3");
        var t3Manager = Substitute.For<ISubscriptionManagement>();
        var query = new SubscriptionQuery { User = new UserId("1"), Level = SubscriptionLevel.User };
        t3Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S11], Next: null)));
        await using var host = await EndpointHost.StartAsync(EndpointHost.WithSignedInUser, services: services =>
        {
            services.AddKeyedSingleton<ISubscriptionQueries>(TenantKey.For(t3), t3Manager);
            services.AddKeyedSingleton<ISubscriptionCommands>(TenantKey.For(t3), t3Manager);
        });
        host.T2Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S6], Next: null)));

        // Act
        using var userOfT2 = await host.GetAsync("/subscriptions/me", user: "1", tenant: EndpointHost.T2.Value);
        using var userOfT3 = await host.GetAsync("/subscriptions/me", user: "1", tenant: t3.Value);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, $$"""{"items":[{{ExpectedJson.S6}}],"next":null}""", HttpStatusCode.OK, $$"""{"items":[{{ExpectedJson.S11}}],"next":null}"""),
            (userOfT2.StatusCode, await userOfT2.Content.ReadAsStringAsync(Ct), userOfT3.StatusCode, await userOfT3.Content.ReadAsStringAsync(Ct)));
    }

    /// <summary>
    /// Asserts the exception of the rule of the current tenant. The rule of the current user throws the same type with the
    /// same parameter name, so the assert also reads the start of the message, which names the setup option.
    /// </summary>
    private static void AssertTheRuleOfTheCurrentTenant(Exception? exception)
    {
        var argument = Assert.IsType<ArgumentException>(exception);
        Assert.Equal(
            ("configure", true),
            (argument.ParamName, argument.Message.StartsWith("The options of MapMsgHatchMySubscriptions must set CurrentTenant", StringComparison.Ordinal)));
    }

    private static WebApplication AppWith(Action<MsgHatchBuilder> tenants)
    {
        var builder = WebApplication.CreateSlimBuilder();
        tenants(builder.Services.AddMsgHatch());
        return builder.Build();
    }
}
