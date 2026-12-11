using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Api.Client.Tests.Unit;

/// <summary>The setup method of the tenant API client (D394): the options, the requests, the rules before a call, and the selection.</summary>
public sealed class TenantApiClientExtensionsUnitTests
{
    private const string _section = MsgHatchOptions.DefaultSectionKey + ":" + TenantApiClientOptions.SectionKey;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, Dictionary<string, string?>, string> InvalidOptionsRows => new()
    {
        { "no base address", new() { [$"{_section}:Prefix"] = "/tenants" }, "BaseAddress" },
        { "an http base address of another host", new() { [$"{_section}:BaseAddress"] = "http://api.example.com" }, "BaseAddress" },
        { "a timeout over 10 minutes", new() { [$"{_section}:BaseAddress"] = "https://api.example.com", [$"{_section}:Timeout"] = "00:10:01" }, "Timeout" },
    };

    [Fact]
    public async Task UseTenantApiClient_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            ["Messaging:TenantApiClient:BaseAddress"] = "https://api.example.com",
            [$"{_section}:Prefix"] = "/other",
        };
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None, "Messaging").UseTenantApiClient().Services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TenantApiClientOptions>>().Value;

        // Assert
        Assert.Equal(("https://api.example.com/", "/tenants", TimeSpan.FromSeconds(30)), (options.BaseAddress?.AbsoluteUri, options.Prefix, options.Timeout));
    }

    [Theory]
    [MemberData(nameof(InvalidOptionsRows))]
    public async Task UseTenantApiClient_InvalidOptions_GivesAnOptionsErrorAtStart(string row, Dictionary<string, string?> configuration, string member)
    {
        // Arrange
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseTenantApiClient().Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(
            (row, typeof(TenantApiClientOptions), true),
            (row, failure.OptionsType, failure.Failures.Any(text => text.Contains(member, StringComparison.Ordinal))));
    }

    [Fact]
    public async Task UseTenantApiClient_OptionsFromTheConfiguration_SendsEachRequestToTheBaseAddressAndThePrefixWithTheEscapedTenant()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{ "items": [], "next": null }""");
        var configuration = new Dictionary<string, string?>
        {
            [$"{_section}:BaseAddress"] = "https://api.example.com/api",
            [$"{_section}:Prefix"] = "/admin/tenants",
        };
        await using var provider = TestHost.CreateServices(configuration: configuration).AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTenantApiClient(configureHttp: http => http.ConfigurePrimaryHttpMessageHandler(() => handler)).Services.Build();
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<ITenantQueries>();
        var commands = scope.ServiceProvider.GetRequiredService<ITenantCommands>();

        // Act
        await queries.GetTenantsAsync(new TenantQuery { Limit = 20, After = new TenantId("a/b") }, Ct);
        await commands.DeleteTenantAsync(new TenantId("Zürich 1"), Ct);

        // Assert
        Assert.Equal(
            "https://api.example.com/api/admin/tenants?limit=20&after=a%2Fb, https://api.example.com/api/admin/tenants/Z%C3%BCrich%201",
            string.Join(", ", handler.Uris.Select(static uri => uri.AbsoluteUri)));
    }

    [Fact]
    public async Task UseTenantApiClient_CallsThatBreakARuleOrOfATenantKey_SendNoRequest_D234()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTenantApiClient(new Uri("https://api.example.com"), http => http.ConfigurePrimaryHttpMessageHandler(() => handler)).Services.Build();
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<ITenantQueries>();
        var commands = scope.ServiceProvider.GetRequiredService<ITenantCommands>();
        var ofATenant = scope.ServiceProvider.GetRequiredKeyedService<ITenantCommands>(TenantTestHost.T1);

        // Act
        FailureType?[] errors =
        [
            (await queries.GetTenantsAsync(new TenantQuery { Limit = 501 }, Ct)).Failure?.Type,
            (await queries.GetTenantAsync(default, Ct)).Failure?.Type,
            (await commands.SaveTenantAsync(TenantTestHost.AnEntry("north", revision: -1), Ct)).Failure?.Type,
            (await ofATenant.DeleteTenantAsync(new TenantId("north"), Ct))?.Type,
        ];

        // Assert
        Assert.Equal([FailureTypes.ValidationFailed, FailureTypes.ValidationFailed, FailureTypes.ValidationFailed, FailureTypes.Rejected], errors);
        Assert.Empty(handler.Uris);
    }

    [Fact]
    public async Task UseTenantApiClient_AndAnotherSelection_GivesTheSetupErrorThatNamesBoth()
    {
        // Arrange
        var builder = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTenantApiClient(new Uri("https://api.example.com"))
            .UseTenantQueries(static (_, _) => Substitute.For<ITenantQueries>());
        await using var provider = builder.Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Contains(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseTenantApiClient and UseTenantQueries select an implementation of ITenantQueries.", StringComparison.Ordinal));
    }
}
