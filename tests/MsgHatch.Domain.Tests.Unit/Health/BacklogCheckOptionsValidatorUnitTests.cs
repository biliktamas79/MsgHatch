using Microsoft.Extensions.Options;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Health;

public sealed class BacklogCheckOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<BacklogCheckOptions> _validator =
        OptionsFailures.ValidatorOf<BacklogCheckOptions>(static builder => builder.WithOutboxBacklogHealthCheck());

    private const string _timeout = nameof(BacklogCheckOptions.Timeout);
    private const string _cacheDuration = nameof(BacklogCheckOptions.CacheDuration);
    private const string _stuckAfter = nameof(BacklogCheckOptions.StuckAfter);
    private const string _tags = nameof(BacklogCheckOptions.Tags);
    private const string _name = nameof(BacklogCheckOptions.Name);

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

    public static TheoryData<TimeSpan, string[]> StuckAfterRows => new()
    {
        { TimeSpan.FromMinutes(1) - TimeSpan.FromMilliseconds(1), [_stuckAfter] },
        { TimeSpan.FromMinutes(1), [] },
        { TimeSpan.FromDays(1), [] },
        { TimeSpan.FromDays(1) + TimeSpan.FromMilliseconds(1), [_stuckAfter] },
    };

    public static TheoryData<string, string[]> TagRows => new()
    {
        { "ready", [] },
        { "", [_tags] },
        { " ", [_tags] },
    };

    public static TheoryData<string, string[]> NameRows => new()
    {
        { "backlog", [] },
        { "", [_name] },
        { " ", [_name] },
    };

    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new BacklogCheckOptions());

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void Validate_Timeout_FailsOutsideTheRange(TimeSpan? value, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new BacklogCheckOptions { Timeout = value });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(CacheDurationRows))]
    public void Validate_CacheDuration_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new BacklogCheckOptions { CacheDuration = value });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(StuckAfterRows))]
    public void Validate_StuckAfter_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Act
        var result = _validator.Validate(Options.DefaultName, new BacklogCheckOptions { StuckAfter = value });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TagRows))]
    public void Validate_Tag_FailsWhenEmptyOrWhiteSpace(string tag, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new BacklogCheckOptions { Tags = { "live", tag } };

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
        var result = _validator.Validate(Options.DefaultName, new BacklogCheckOptions { Name = name });

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
