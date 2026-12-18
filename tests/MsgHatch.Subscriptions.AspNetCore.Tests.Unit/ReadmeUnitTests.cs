using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() =>
        ReadmeCheck.AssertOptionsTables(typeof(SubscriptionEndpointOptions), typeof(MySubscriptionEndpointOptions));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MapMsgHatchSubscriptions_ReadmeSetup_MapsNoMeRoute()
    {
        // Arrange
        await using var app = await BuildAppAsync();

        // Act
        #region readme:setup
        app.MapMsgHatchSubscriptions()
            .RequireAuthorization("SubscriptionAdmin");
        #endregion

        // Assert
        var patterns = RoutePatterns(app);
        Assert.NotEmpty(patterns);
        Assert.DoesNotContain(patterns, IsMeRoute);
    }

    [Fact]
    public async Task MapMsgHatchMySubscriptions_SetupOfTheReadme_GivesTheAdministratorPolicyOnlyToTheAdministratorRoutes_D357()
    {
        // Arrange
        await using var app = await BuildAppAsync();

        // Act
        #region readme:setup-me
        app.MapMsgHatchSubscriptions()
            .RequireAuthorization("SubscriptionAdmin");
        app.MapMsgHatchMySubscriptions(o =>
        {
            o.CurrentUser = user => user.FindFirstValue("sub") is { } id ? UserId.Create(id).Value : null;
            o.Channels.Add(EmailChannel.Id);
        }).RequireAuthorization();
        #endregion

        // Assert
        var policies = PoliciesOfTheMeAndTheOtherRoutes(app);
        Assert.Equal(("default", "SubscriptionAdmin,default"), (policies[true], policies[false]));
    }

    [Fact]
    public async Task MapMsgHatchSubscriptions_ReadmeTenants_GivesTheRuleOfTheSnippetToTheRoutesOfTheGroup_D369()
    {
        // Arrange
        await using var app = await BuildAppAsync();

        // Act
        #region readme:tenants
        app.MapMsgHatchSubscriptions(configure: o => o.CanAccess = (caller, tenant, ct) =>
                ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
            .RequireAuthorization("SubscriptionAdmin");
        #endregion

        // Assert
        var canAccess = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .First(route => route.RoutePattern.RawText!.StartsWith("/subscriptions", StringComparison.Ordinal))
            .Metadata.GetMetadata<SubscriptionEndpointOptions>()!.CanAccess!;
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant", "t2")], "Test"));
        Assert.Equal(
            (true, false, true),
            (await canAccess(caller, new TenantId("t2"), Ct), await canAccess(caller, new TenantId("t3"), Ct), await canAccess(caller, null, Ct)));
    }

    [Fact]
    public async Task MapMsgHatchMySubscriptions_ReadmeTenantsMe_MapsTheMeRoutesInAHostWithATenantSource_D476()
    {
        // Arrange
        await using var app = await BuildAppAsync(static msgHatch => msgHatch.UseTenantSource(static _ => Substitute.For<ITenantSource>()));

        // Act
        #region readme:tenants-me
        app.MapMsgHatchMySubscriptions(o =>
        {
            o.CurrentUser = user => user.FindFirstValue("sub") is { } id ? UserId.Create(id).Value : null;
            o.CurrentTenant = user => user.FindFirstValue("tenant") is { } id ? TenantId.Create(id).Value : null;
            o.Channels.Add(EmailChannel.Id);
        }).RequireAuthorization();
        #endregion

        // Assert
        Assert.Contains(RoutePatterns(app), IsMeRoute);
    }

    private static Dictionary<bool, string> PoliciesOfTheMeAndTheOtherRoutes(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .GroupBy(route => IsMeRoute(route.RoutePattern.RawText!))
            .ToDictionary(
                group => group.Key,
                group => string.Join(
                    ",",
                    group.SelectMany(route => route.Metadata.GetOrderedMetadata<IAuthorizeData>())
                        .Select(static data => data.Policy ?? "default").Distinct().Order(StringComparer.Ordinal)));

    private static Task<WebApplication> BuildAppAsync(Action<MsgHatchBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        var msgHatch = builder.Services.AddMsgHatch().UseInMemoryStores().UseSubscriptions().UseInMemorySubscriptionStore();
        configure?.Invoke(msgHatch);
        return Task.FromResult(builder.Build());
    }

    private static bool IsMeRoute(string pattern) =>
        pattern == "/subscriptions/me" || pattern.StartsWith("/subscriptions/me/", StringComparison.Ordinal);

    private static List<string> RoutePatterns(WebApplication app) =>
        [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().Select(route => route.RoutePattern.RawText!)];
}
