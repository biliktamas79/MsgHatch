using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Shared;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(DeliveryEndpointOptions));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MapMsgHatchDelivery_ReadmeSetup_MapsTheEndpointsOfTheThreeGroups()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        builder.Services.AddMsgHatch().UseInMemoryStores();
        await using var app = builder.Build();

        // Act
        #region readme:setup
        app.MapMsgHatchDelivery()
            .RequireAuthorization("DeliveryAdmin");
        app.MapMsgHatchDeliveryContent()
            .RequireAuthorization("DeliveryContent");
        app.MapMsgHatchDeliveryGlobal()
            .RequireAuthorization("DeliveryAdmin");
        app.MapMsgHatchRegistry()
            .RequireAuthorization("RegistryAdmin");
        app.MapMsgHatchTenants()
            .RequireAuthorization("TenantRegistryAdmin");
        #endregion

        // Assert
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();
        Assert.Contains(routes, route => route.RoutePattern.RawText!.StartsWith("/delivery", StringComparison.Ordinal));
        Assert.Contains(routes, route => route.RoutePattern.RawText!.StartsWith("/registry", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MapMsgHatchDelivery_ReadmeTenants_GivesTheRuleOfTheSnippetToTheRoutesOfTheGroup_D369()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        builder.Services.AddMsgHatch().UseInMemoryStores();
        await using var app = builder.Build();

        // Act
        #region readme:tenants
        app.MapMsgHatchDelivery(configure: o => o.CanAccess = (caller, tenant, ct) =>
                ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
            .RequireAuthorization("DeliveryAdmin");
        #endregion

        // Assert
        var canAccess = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .First(route => route.RoutePattern.RawText!.StartsWith("/delivery", StringComparison.Ordinal))
            .Metadata.GetMetadata<DeliveryEndpointOptions>()!.CanAccess!;
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant", "t2")], "Test"));
        Assert.Equal(
            (true, false, true),
            (await canAccess(caller, new TenantId("t2"), Ct), await canAccess(caller, new TenantId("t3"), Ct), await canAccess(caller, null, Ct)));
    }

    [Fact]
    public async Task MapMsgHatchTraffic_ReadmeSetup_MapsTheHubAndSetsItsRulesInTheServices_D385()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        builder.Services.AddSignalR();
        builder.Services.AddMsgHatch().UseInMemoryStores().UseTrafficMonitoring();
        #region readme:traffic-rules
        builder.Services.Configure<TrafficHubOptions>(o => o.CanWatch = (caller, tenant, company, ct) => ValueTask.FromResult(caller.IsInRole("TrafficAdmin")));
        #endregion
        await using var app = builder.Build();

        // Act
        #region readme:traffic
        app.MapMsgHatchTraffic().RequireAuthorization();
        #endregion

        // Assert
        var hubs = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .Where(route => route.RoutePattern.RawText == "/hubs/traffic");
        Assert.NotEmpty(hubs);
        Assert.NotNull(app.Services.GetRequiredService<IOptions<TrafficHubOptions>>().Value.CanWatch);
    }
}
