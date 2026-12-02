using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(TemplateEndpointOptions));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MapMsgHatchTemplates_ReadmeSetup_MapsTheEndpointsUnderTheDefaultPrefix()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        builder.Services.AddMsgHatch().UseInMemoryStores().UseFileTemplates("Templates");
        await using var app = builder.Build();

        // Act
        #region readme:setup
        app.MapMsgHatchTemplates()
            .RequireAuthorization("TemplateAdmin");
        #endregion

        // Assert
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();
        Assert.All(routes, route => Assert.StartsWith("/templates", route.RoutePattern.RawText, StringComparison.Ordinal));
        Assert.NotEmpty(routes);
    }

    [Fact]
    public async Task MapMsgHatchTemplates_ReadmeTenants_GivesTheRuleOfTheSnippetToTheRoutesOfTheGroup_D369()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        builder.Services.AddMsgHatch().UseInMemoryStores().UseFileTemplates("Templates");
        await using var app = builder.Build();

        // Act
        #region readme:tenants
        app.MapMsgHatchTemplates(configure: o => o.CanAccess = (caller, tenant, ct) =>
                ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
            .RequireAuthorization("TemplateAdmin");
        #endregion

        // Assert
        var canAccess = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .First(route => route.RoutePattern.RawText!.StartsWith("/templates", StringComparison.Ordinal))
            .Metadata.GetMetadata<TemplateEndpointOptions>()!.CanAccess!;
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant", "t2")], "Test"));
        Assert.Equal(
            (true, false, true),
            (await canAccess(caller, new TenantId("t2"), Ct), await canAccess(caller, new TenantId("t3"), Ct), await canAccess(caller, null, Ct)));
    }
}
