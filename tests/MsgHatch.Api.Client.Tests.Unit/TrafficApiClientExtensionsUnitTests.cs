using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;

namespace MsgHatch.Api.Client.Tests.Unit;

/// <summary>The setup methods of the client of the traffic hub (D347): the options and the selection.</summary>
public sealed class TrafficApiClientExtensionsUnitTests
{
    private const string _section = MsgHatchOptions.DefaultSectionKey + ":" + TrafficApiClientOptions.SectionKey;

    public static TheoryData<string, Dictionary<string, string?>, string> InvalidOptionsRows => new()
    {
        { "no base address", new() { [$"{_section}:HubPath"] = "/hubs/traffic" }, "BaseAddress" },
        { "a relative base address", new() { [$"{_section}:BaseAddress"] = "api/traffic" }, "BaseAddress" },
        { "H-18: an http base address of another host", new() { [$"{_section}:BaseAddress"] = "http://api.example.com" }, "BaseAddress" },
        { "H-18: a base address of another scheme", new() { [$"{_section}:BaseAddress"] = "ftp://api.example.com" }, "BaseAddress" },
        { "an empty hub path", new() { [$"{_section}:BaseAddress"] = "https://api.example.com", [$"{_section}:HubPath"] = "" }, "HubPath" },
    };

    [Fact]
    public async Task UseTrafficApiClient_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            ["Messaging:TrafficApiClient:BaseAddress"] = "https://api.example.com",
            ["Messaging:TrafficApiClient:HubPath"] = "/admin/traffic",
            [$"{_section}:HubPath"] = "/other",
        };
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None, "Messaging").UseTrafficApiClient().Services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TrafficApiClientOptions>>().Value;

        // Assert
        Assert.Equal(("https://api.example.com/", "/admin/traffic"), (options.BaseAddress?.AbsoluteUri, options.HubPath));
    }

    [Theory]
    [InlineData("https://api.example.com")]
    [InlineData("http://localhost:5080")]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://[::1]:5080")]
    public async Task UseTrafficApiClient_HttpsOrLoopbackBaseAddress_PassesTheStartupValidation_D385(string address)
    {
        // Arrange
        var configuration = new Dictionary<string, string?> { [$"{_section}:BaseAddress"] = address };
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseTrafficApiClient().Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Theory]
    [MemberData(nameof(InvalidOptionsRows))]
    public async Task UseTrafficApiClient_InvalidOptions_GivesAnOptionsErrorAtStart(string row, Dictionary<string, string?> configuration, string member)
    {
        // Arrange
        await using var provider = TestHost.CreateServices(configuration: configuration)
            .AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseTrafficApiClient().Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(
            (row, typeof(TrafficApiClientOptions), true),
            (row, failure.OptionsType, failure.Failures.Any(text => text.Contains(member, StringComparison.Ordinal))));
    }

    [Fact]
    public async Task UseTrafficApiClient_BaseAddressAndTokenProvider_SetsTheOptionsWithTheDefaultHubPath()
    {
        // Arrange
        Func<Task<string?>> token = static () => Task.FromResult<string?>("token");
        await using var provider = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTrafficApiClient(new Uri("https://api.example.com"), token).Services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TrafficApiClientOptions>>().Value;

        // Assert
        Assert.Equal(("https://api.example.com/", "/hubs/traffic", token), (options.BaseAddress?.AbsoluteUri, options.HubPath, options.AccessTokenProvider));
    }

    [Fact]
    public async Task UseTrafficApiClient_AndAnotherSelection_GivesTheSetupErrorThatNamesBoth()
    {
        // Arrange
        var builder = TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTrafficApiClient(new Uri("https://api.example.com"))
            .UseTrafficQueries(static (_, _) => Substitute.For<ITrafficQueries>());
        await using var provider = builder.Services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Contains(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            failure => failure.StartsWith($"UseTrafficApiClient and {nameof(MsgHatchBuilder.UseTrafficQueries)} select an implementation of {nameof(ITrafficQueries)}.", StringComparison.Ordinal));
    }
}
