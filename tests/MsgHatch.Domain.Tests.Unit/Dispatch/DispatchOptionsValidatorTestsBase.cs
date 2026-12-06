using Microsoft.Extensions.Options;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>
/// The rules of <see cref="DispatchOptions"/> (D64), which the source-generated validator of each subclass checks, also the
/// rules of the base class (D492). Each subclass gets them with one test class.
/// </summary>
/// <typeparam name="TOptions">The options type of the validator.</typeparam>
/// <param name="name">The name of the options.</param>
public abstract class DispatchOptionsValidatorTestsBase<TOptions>(string name)
    where TOptions : DispatchOptions, new()
{
    private readonly IValidateOptions<TOptions> _validator = OptionsFailures.ValidatorOf<TOptions>(static _ => { });

    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Arrange
        var options = new TOptions();

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.MaxDegreeOfParallelismRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_MaxDegreeOfParallelism_FailsOutsideTheRange(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { MaxDegreeOfParallelism = value, QueueCapacity = 4096 };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.QueueCapacityRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_QueueCapacity_FailsOutsideTheRange(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { MaxDegreeOfParallelism = 1, QueueCapacity = value };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.LeaseRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_Lease_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { Lease = value, LeaseSafetyMargin = TimeSpan.Zero };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.LeaseSafetyMarginRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_LeaseSafetyMargin_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { Lease = TimeSpan.FromHours(1), LeaseSafetyMargin = value };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.PollIntervalRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_PollInterval_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { PollInterval = value, MaxPollInterval = TimeSpan.FromHours(1) };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.MaxPollIntervalRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_MaxPollInterval_FailsOutsideTheRange(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { PollInterval = TimeSpan.FromMilliseconds(10), MaxPollInterval = value };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.QueueCapacityAndParallelismRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_QueueCapacityLessThanTheParallelism_Fails(int parallelism, int queueCapacity, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { MaxDegreeOfParallelism = parallelism, QueueCapacity = queueCapacity };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.LeaseAndSafetyMarginRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_SafetyMarginThatIsNotLessThanTheLease_Fails(TimeSpan lease, TimeSpan margin, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { Lease = lease, LeaseSafetyMargin = margin };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(DispatchOptionsValidatorRows.PollIntervalAndMaxPollIntervalRows), MemberType = typeof(DispatchOptionsValidatorRows))]
    public void Validate_MaxPollIntervalLessThanThePollInterval_Fails(TimeSpan poll, TimeSpan maxPoll, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TOptions { PollInterval = poll, MaxPollInterval = maxPoll };

        // Act
        var result = _validator.Validate(name, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
