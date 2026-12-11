using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Api.Client.DependencyInjection;
using MsgHatch.Subscriptions.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using NSubstitute;

namespace MsgHatch.Subscriptions.Api.Client.Tests.Unit;

/// <summary>The setup methods of the subscription API client (D227, D231): the options, the selections, a host with no role, and the public types.</summary>
public sealed class SubscriptionApiClientExtensionsUnitTests
{
    private const string _section = MsgHatchOptions.DefaultSectionKey + ":" + SubscriptionApiClientOptions.SectionKey;
    private const string _oneSelection = "Only one setup method may select the implementation of an interface (D62). Keep one of these calls.";
    private const string _anId = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, Dictionary<string, string?>, string> InvalidOptionsRows => new()
    {
        { "no base address", new() { [$"{_section}:Prefix"] = "/subscriptions" }, "BaseAddress" },
        { "a relative base address", new() { [$"{_section}:BaseAddress"] = "api" }, "BaseAddress" },
        { "H-18: an http base address of another host", new() { [$"{_section}:BaseAddress"] = "http://api.example.com" }, "BaseAddress" },
        { "H-18: a base address of another scheme", new() { [$"{_section}:BaseAddress"] = "ftp://api.example.com" }, "BaseAddress" },
        { "a timeout under 1 second", new() { [$"{_section}:BaseAddress"] = "https://api.example.com", [$"{_section}:Timeout"] = "00:00:00.999" }, "Timeout" },
    };

    public static TheoryData<string, string> TwoSelectionRows => new()
    {
        { "UseSubscriptionApiClient", $"UseSubscriptionApiClient and UseSubscriptionCommands select an implementation of ISubscriptionCommands. {_oneSelection}" },
        { "UseSubscriptionQueriesApiClient", $"UseSubscriptionQueriesApiClient and UseRoutingVerifier select an implementation of IRoutingVerifier. {_oneSelection}" },
        { "UseSubscriptionCommandsApiClient", $"UseSubscriptionCommandsApiClient and UseSubscriptionCommands select an implementation of ISubscriptionCommands. {_oneSelection}" },
    };

    [Fact]
    public async Task UseSubscriptionApiClient_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        var builder = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:SubscriptionApiClient:BaseAddress"] = "https://api.example.com",
            [$"{_section}:Prefix"] = "/other",
        }).AddMsgHatch(static o => o.Roles = MsgHatchRoles.None, "Messaging");
        builder.UseSubscriptionApiClient();
        await using var provider = builder.Services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SubscriptionApiClientOptions>>().Value;

        // Assert
        Assert.Equal(("https://api.example.com/", "/subscriptions"), (options.BaseAddress?.AbsoluteUri, options.Prefix));
    }

    [Fact]
    public async Task UseSubscriptionQueriesAndCommandsApiClient_ConfigSectionPath_SendEachRequestToTheBaseAddressUnderTheRoot()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{"items":[],"next":null}""");
        var builder = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:SubscriptionApiClient:BaseAddress"] = "https://api.example.com",
            [$"{_section}:Prefix"] = "/other",
        }).AddMsgHatch(static o => o.Roles = MsgHatchRoles.None, "Messaging");
        builder.UseSubscriptionQueriesApiClient(configureHttp: http => http.ConfigurePrimaryHttpMessageHandler(() => handler))
            .UseSubscriptionCommandsApiClient(configureHttp: http => http.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = builder.Services.Build();

        // Act
        await SendAQueryAndACommandAsync(provider);

        // Assert
        Assert.Equal(
            ["https://api.example.com/subscriptions?limit=100", $"https://api.example.com/subscriptions/{_anId}"],
            handler.Uris.Select(static uri => uri.AbsoluteUri));
    }

    [Fact]
    public async Task UseSubscriptionQueriesAndCommandsApiClient_TwoBaseAddresses_SendEachRequestToTheBaseAddressOfItsCall_H15()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{"items":[],"next":null}""");
        var builder = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None);
        builder.UseSubscriptionQueriesApiClient(new Uri("https://queries.example.com"), http => http.ConfigurePrimaryHttpMessageHandler(() => handler))
            .UseSubscriptionCommandsApiClient(new Uri("https://commands.example.com"), http => http.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = builder.Services.Build();

        // Act
        await SendAQueryAndACommandAsync(provider);

        // Assert
        Assert.Equal(
            ["https://queries.example.com/subscriptions?limit=100", $"https://commands.example.com/subscriptions/{_anId}"],
            handler.Uris.Select(static uri => uri.AbsoluteUri));
    }

    [Fact]
    public async Task UseSubscriptionQueriesApiClient_BaseAddressOnlyFromServicesConfigure_GivesAnOptionsErrorAtStart_H15()
    {
        // Arrange
        var builder = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None);
        builder.Services.Configure<SubscriptionApiClientOptions>(static o => o.BaseAddress = new Uri("https://api.example.com")); // the options of the default name only
        builder.UseSubscriptionQueriesApiClient();
        await using var provider = builder.Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(
            (typeof(SubscriptionApiClientOptions), true),
            (failure.OptionsType, failure.Failures.Any(static text => text.Contains("BaseAddress", StringComparison.Ordinal))));
    }

    [Theory]
    [InlineData("https://api.example.com")]
    [InlineData("http://localhost:5080")]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://[::1]:5080")]
    public async Task UseSubscriptionApiClient_HttpsOrLoopbackBaseAddress_PassesTheStartupValidation_D385(string address)
    {
        // Arrange
        var configuration = new Dictionary<string, string?> { [$"{_section}:BaseAddress"] = address };
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseSubscriptionApiClient().Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Theory]
    [MemberData(nameof(InvalidOptionsRows))]
    public async Task UseSubscriptionApiClient_InvalidOptions_GivesAnOptionsErrorAtStart(string row, Dictionary<string, string?> configuration, string member)
    {
        // Arrange
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseSubscriptionApiClient().Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(
            (row, typeof(SubscriptionApiClientOptions), true),
            (row, failure.OptionsType, failure.Failures.Any(text => text.Contains(member, StringComparison.Ordinal))));
    }

    [Fact]
    public async Task UseSubscriptionApiClient_OptionsFromTheConfiguration_SendsEachRequestToTheBaseAddressAndThePrefix()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{"items":[],"next":null}""");
        var configuration = new Dictionary<string, string?>
        {
            [$"{_section}:BaseAddress"] = "https://api.example.com/api/",
            [$"{_section}:Prefix"] = "admin/subscriptions",
        };
        await using var provider = TestHost.CreateServices(configuration: configuration).AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseSubscriptionApiClient(configureHttp: http => http.ConfigurePrimaryHttpMessageHandler(() => handler)).Services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var subscriptions = await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct);

        // Assert
        Assert.Equal((0, "https://api.example.com/api/admin/subscriptions?limit=100"), (subscriptions.Value.Items.Count, Assert.Single(handler.Uris).AbsoluteUri));
    }

    [Fact]
    public async Task UseSubscriptionApiClient_BaseAddressOnly_GivesTheDefaultsOfMapMsgHatchSubscriptions()
    {
        // Arrange
        const string baseAddress = "https://api.example.com/api";
        await using var provider = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseSubscriptionApiClient(new Uri(baseAddress)).Services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SubscriptionApiClientOptions>>().Value;

        // Assert
        Assert.Equal((baseAddress, "/subscriptions", TimeSpan.FromSeconds(30)), (options.BaseAddress?.AbsoluteUri, options.Prefix, options.Timeout));
    }

    private static async Task SendAQueryAndACommandAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct);
        await scope.ServiceProvider.GetRequiredService<ISubscriptionCommands>().DeleteAsync(Guid.Parse(_anId), Ct);
    }

    [Theory]
    [MemberData(nameof(TwoSelectionRows))]
    public async Task Selection_ClientAndAnotherSelectionOfOneInterface_GivesTheSetupErrorThatNamesBoth(string method, string expected)
    {
        // Arrange
        var builder = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None);
        var baseAddress = new Uri("https://api.example.com");
        _ = method switch
        {
            "UseSubscriptionApiClient" => builder.UseSubscriptionApiClient(baseAddress),
            "UseSubscriptionQueriesApiClient" => builder.UseSubscriptionQueriesApiClient(baseAddress),
            _ => builder.UseSubscriptionCommandsApiClient(baseAddress),
        };
        _ = method == "UseSubscriptionQueriesApiClient"
            ? builder.UseRoutingVerifier(static (_, _) => Substitute.For<IRoutingVerifier>())
            : builder.UseSubscriptionCommands(static (_, _) => Substitute.For<ISubscriptionCommands>());
        await using var provider = builder.Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Contains(expected, Assert.IsType<OptionsValidationException>(exception).Failures);
    }

    [Fact]
    public async Task HostWithNoRole_OnlyTheClients_StartsAndResolvesTheThreeInterfacesOfEachKey()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseSubscriptionApiClient(new Uri("https://api.example.com"));
        using var host = builder.Build();
        var tenant = TenantKey.For(new TenantId("t1"));

        // Act
        await host.StartAsync(Ct);
        await using var scope = host.Services.CreateAsyncScope();
        object[] services =
        [
            scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>(), scope.ServiceProvider.GetRequiredService<ISubscriptionCommands>(),
            scope.ServiceProvider.GetRequiredService<IRoutingVerifier>(), scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(tenant),
            scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionCommands>(tenant), scope.ServiceProvider.GetRequiredKeyedService<IRoutingVerifier>(tenant),
        ];
        await host.StopAsync(Ct);

        // Assert
        Assert.Equal(6, services.Distinct().Count());
    }

    [Fact]
    public void PublicTypes_ClientPackage_AreTheOptionsAndTheSetupClassWithNoTypeOfSystemNetHttp_D380()
    {
        // Arrange
        var assembly = typeof(SubscriptionApiClientOptions).Assembly;

        // Act
        var types = assembly.GetExportedTypes();
        var httpTypes = types
            .SelectMany(static type => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .SelectMany(TypesOf)
            .Where(static type => type.Namespace == "System.Net.Http");

        // Assert
        Assert.Equal(
            ("SubscriptionApiClientExtensions, SubscriptionApiClientOptions", ""),
            (string.Join(", ", types.Select(static type => type.Name).Order(StringComparer.Ordinal)), string.Join(", ", httpTypes)));
    }

    private static IEnumerable<Type> TypesOf(MemberInfo member) => member switch
    {
        MethodInfo method => [method.ReturnType, .. method.GetParameters().Select(static parameter => parameter.ParameterType)],
        PropertyInfo property => [property.PropertyType],
        FieldInfo field => [field.FieldType],
        ConstructorInfo constructor => [.. constructor.GetParameters().Select(static parameter => parameter.ParameterType)],
        _ => [],
    };
}
