using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Health;

public sealed class ChannelCheckOptionsValidatorUnitTests
{
    private const string _options = "Test";

    private static readonly IValidateOptions<ChannelCheckOptions> _validator =
        OptionsFailures.ValidatorOf<ChannelCheckOptions>(static builder => builder.WithChannelHealthCheck(TestChannel.Id));

    private const string _timeout = nameof(ChannelCheckOptions.Timeout);
    private const string _downStatus = nameof(ChannelCheckOptions.DownStatus);
    private const string _cacheDuration = nameof(ChannelCheckOptions.CacheDuration);
    private const string _trafficWindow = nameof(ChannelCheckOptions.TrafficWindow);
    private const string _providerCheckAfter = nameof(ChannelCheckOptions.ProviderCheckAfter);
    private const string _tags = nameof(ChannelCheckOptions.Tags);
    private const string _name = nameof(ChannelCheckOptions.Name);

    public static TheoryData<TimeSpan?, string[]> TimeoutRows => new()
    {
        { null, [] },
        { TimeSpan.Zero, [_timeout] },
        { TimeSpan.FromMilliseconds(1), [] },
        { TimeSpan.FromMinutes(5), [] },
        { TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(1), [_timeout] },
    };

    public static TheoryData<TimeSpan, string[]> CacheDurationRows => new()
    {
        { TimeSpan.FromTicks(-1), [_cacheDuration] },
        { TimeSpan.Zero, [] },
        { TimeSpan.FromMinutes(5), [] },
        { TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(1), [_cacheDuration] },
    };

    public static TheoryData<TimeSpan, string[]> TrafficWindowRows => new()
    {
        { TimeSpan.FromTicks(-1), [_trafficWindow] },
        { TimeSpan.Zero, [] },
        { TimeSpan.FromHours(1), [] },
        { TimeSpan.FromHours(1) + TimeSpan.FromMilliseconds(1), [_trafficWindow] },
    };

    public static TheoryData<TimeSpan?, string[]> ProviderCheckAfterRows => new()
    {
        { null, [] },
        { TimeSpan.FromMinutes(1) - TimeSpan.FromMilliseconds(1), [_providerCheckAfter] },
        { TimeSpan.FromMinutes(1), [] },
        { TimeSpan.FromDays(1), [] },
        { TimeSpan.FromDays(1) + TimeSpan.FromMilliseconds(1), [_providerCheckAfter] },
    };

    public static TheoryData<HealthStatus, string[]> DownStatusRows => new()
    {
        { HealthStatus.Healthy, [_downStatus] },
        { HealthStatus.Degraded, [] },
        { HealthStatus.Unhealthy, [] },
    };

    public static TheoryData<string, string[]> TagRows => new()
    {
        { "ready", [] },
        { "", [_tags] },
        { " ", [_tags] },
    };

    public static TheoryData<string, string[]> NameRows => new()
    {
        { "test", [] },
        { "", [_name] },
        { " ", [_name] },
    };

    [Fact]
    public async Task Validate_DefaultsOfTheSetup_Succeeds()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().AddTestChannel().WithChannelHealthCheck(TestChannel.Id);
        await using var provider = services.Build();
        var options = provider.GetRequiredService<IOptionsMonitor<ChannelCheckOptions>>().Get(_options);

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void Validate_Timeout_FailsOutsideTheRange(TimeSpan? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.Timeout = value;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(CacheDurationRows))]
    public void Validate_CacheDuration_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.CacheDuration = value;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TrafficWindowRows))]
    public void Validate_TrafficWindow_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.TrafficWindow = value;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(ProviderCheckAfterRows))]
    public void Validate_ProviderCheckAfter_FailsOutsideTheRange_D437(TimeSpan? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.ProviderCheckAfter = value;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DownStatusRows))]
    public void Validate_DownStatus_FailsForHealthy(HealthStatus value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.DownStatus = value;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TagRows))]
    public void Validate_Tag_FailsWhenEmptyOrWhiteSpace(string tag, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.Tags.Add("live");
        options.Tags.Add(tag);

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(NameRows))]
    public void Validate_Name_FailsWhenEmptyOrWhiteSpace(string name, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AValidOptions();
        options.Name = name;

        // Act
        var result = _validator.Validate(_options, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    private static ChannelCheckOptions AValidOptions() => new() { Name = "msghatch-channel-Test" };
}
