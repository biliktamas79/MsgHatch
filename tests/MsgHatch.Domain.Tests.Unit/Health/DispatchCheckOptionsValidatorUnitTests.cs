using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Health;

public sealed class DispatchCheckOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<DispatchCheckOptions> _validator =
        OptionsFailures.ValidatorOf<DispatchCheckOptions>(static builder => builder.WithDispatchHealthCheck());

    private const string _timeout = nameof(DispatchCheckOptions.Timeout);
    private const string _failureStatus = nameof(DispatchCheckOptions.FailureStatus);
    private const string _tags = nameof(DispatchCheckOptions.Tags);
    private const string _name = nameof(DispatchCheckOptions.Name);

    public static TheoryData<TimeSpan?, string[]> TimeoutRows => new()
    {
        { null, [] },
        { TimeSpan.Zero, [_timeout] },
        { TimeSpan.FromTicks(9_999), [_timeout] },
        { TimeSpan.FromMilliseconds(1), [] },
        { TimeSpan.FromMinutes(5), [] },
        { TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(1), [_timeout] },
    };

    public static TheoryData<HealthStatus, string[]> FailureStatusRows => new()
    {
        { HealthStatus.Healthy, [_failureStatus] },
        { HealthStatus.Degraded, [] },
        { HealthStatus.Unhealthy, [] },
    };

    public static TheoryData<string, string[]> TagRows => new()
    {
        { "live", [] },
        { "", [_tags] },
        { " ", [_tags] },
    };

    public static TheoryData<string, string[]> NameRows => new()
    {
        { "dispatch", [] },
        { "", [_name] },
        { " ", [_name] },
    };

    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new DispatchCheckOptions());

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void Validate_Timeout_FailsOutsideTheRange(TimeSpan? value, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new DispatchCheckOptions { Timeout = value });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(FailureStatusRows))]
    public void Validate_FailureStatus_FailsForHealthy(HealthStatus value, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new DispatchCheckOptions { FailureStatus = value });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TagRows))]
    public void Validate_Tag_FailsWhenEmptyOrWhiteSpace(string tag, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new DispatchCheckOptions { Tags = { "ready", tag } };

        // Act
        var result = _validator.Validate(Options.DefaultName, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(NameRows))]
    public void Validate_Name_FailsWhenEmptyOrWhiteSpace(string name, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new DispatchCheckOptions { Name = name });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
